# -*- coding: utf-8 -*-
"""generar_fixtures_py27.py  --  La parte de generar_fixtures.py que corre en el Python 2.7 de ArcGIS.

No se lanza a mano: lo hace tests/generar_fixtures.py.

    python generar_fixtures_py27.py datos <carpeta>    datos, .lyr y documentos, SIN ArcMap
    python generar_fixtures_py27.py arcmap <carpeta>   marco OLE y guardado final, abre SU ArcMap

Todo es inventado: ni una geometria, ruta o nombre sale de un proyecto. Los valores que las
regresiones comprueban a mano (13 municipios, 5 filas de Lorca, cinco superficies) estan en FILAS.

Lo que costo averiguar:
  - Maplex SI se guarda con ArcObjects desde fuera de ArcMap, pero solo si despues de asignar
    Map.AnnotationEngine se LEE IMapOverposter.OverposterProperties. Sin esa lectura, Save dice
    que si y el documento reabre con el motor estandar (2026-12-16).
  - La clase del marco OLE la sirve ArcMap desde su proceso: fuera no se puede crear. Pegar una
    tabla de Word da una imagen (OlePictureElement), no un marco. La via es Insertar > Objeto,
    cuyo dialogo es el estandar de OLE: sus controles tienen id fijo en cualquier idioma.
  - Un .mxd con marco OLE lo guarda ArcMap, NUNCA arcpy desde fuera: lo corrompe.
"""
import ctypes
import math
import os
import shutil
import struct
import subprocess
import sys
import tempfile
import threading
import time
import uuid
from ctypes import wintypes

import comtypes.client as cc
import comtypes.persist

AQUI = os.path.dirname(os.path.abspath(__file__))
NOMBRE_VEC = u"\xc1reas Naturales de Inter\xe9s Tur\xedstico"

# Municipio, Superficie, Vocacion. El orden importa: FID 0 es el unico de Aledo.
FILAS = [
    (u"Aledo", 3500000.125, u"Gastron\xf3mico"), (u"Pliego", 7500000.5, u"Cultural"),
    (u"Abanilla", 10250000.25, u"Senderismo"), (u"Albudeite", 1175000.375, u"Forestal"),
    (u"Caravaca de la Cruz", 8950000.75, u"Forestal"), (u"Ricote", 3140000.625, u"Cultural"),
    (u"Oj\xf3s", 548784.73, u"Cultural"), (u"Moratalla", 27300000.5, u"Avifauna"),
    (u"Moratalla", 3880000.25, u"Avifauna"), (u"Caravaca de la Cruz", 223469.308, u"Avifauna"),
    (u"Lorca", 582033.61, u"Gastron\xf3mico"), (u"Lorca", 26300000.125, u"Gastron\xf3mico"),
    (u"Lorca", 52000000.5, u"Cultural"), (u"Bullas", 3200000.375, u"Senderismo"),
    (u"Moratalla", 9000000.625, u"Cultural"), (u"Oj\xf3s", 462160.632, u"Avifauna"),
    (u"Moratalla", 6000000.875, u"Avifauna"), (u"Calasparra", 4300000.125, u"Avifauna"),
    (u"Ceheg\xedn", 20600000.25, u"Cultural"), (u"Lorca", 86647873.37, u"Avifauna"),
    (u"Lorca", 16700000.5, u"Cultural"), (u"Calasparra", 6900000.75, u"Cultural"),
    (u"Ulea", 611000.875, u"Cultural"), (u"Moratalla", 38500000.25, u"Avifauna")]
N_RELLENO = 108  # capas apagadas: audit_folder se prueba con mas de 100


def di(texto):
    sys.stdout.write(texto + "\n")
    sys.stdout.flush()


# ---------------------------------------------------------------- ArcObjects por comtypes
class AO(object):
    """Modulos de ArcObjects de la version instalada, cargados al primer uso."""

    def __init__(self, com):
        self.com = com

    def __getattr__(self, nombre):
        m = cc.GetModule(os.path.join(self.com, "esri" + nombre + ".olb"))
        setattr(self, nombre, m)
        return m


def crear(clase, interfaz):
    return cc.CreateObject(clase, interface=interfaz)


def rgb(ao, r, g, b):
    c = crear(ao.Display.RgbColor, ao.Display.IRgbColor)
    c.Red, c.Green, c.Blue = r, g, b
    return c.QueryInterface(ao.Display.IColor)


def linea(ao, color, ancho):
    s = crear(ao.Display.SimpleLineSymbol, ao.Display.ISimpleLineSymbol)
    s.Style = 0
    s.Color = rgb(ao, *color)
    s.Width = ancho
    return s.QueryInterface(ao.Display.ILineSymbol)


def relleno(ao, color, borde):
    s = crear(ao.Display.SimpleFillSymbol, ao.Display.ISimpleFillSymbol)
    s.Style = 0
    s.Color = rgb(ao, *color)
    s.Outline = borde
    return s.QueryInterface(ao.Display.IFillSymbol)


def envolvente(ao, x0, y0, x1, y1):
    e = crear(ao.Geometry.Envelope, ao.Geometry.IEnvelope)
    e.PutCoords(x0, y0, x1, y1)
    return e


def capa_de(ao, lyr, nombre, visible=True):
    """Una instancia NUEVA de la capa de un .lyr. Los .lyr los escribe arcpy: abrir un workspace
    por comtypes da 0x80040228 incluso con licencia (ver generar_fixture_hueco.py)."""
    lf = crear(ao.Carto.LayerFile, ao.Carto.ILayerFile)
    lf.Open(lyr)
    capa = lf.Layer
    lf.Close()
    capa.Name = nombre
    capa.Visible = visible
    return capa


def simple(ao, capa, simbolo):
    r = crear(ao.Carto.SimpleRenderer, ao.Carto.ISimpleRenderer)
    r.Symbol = simbolo.QueryInterface(ao.Display.ISymbol)
    capa.QueryInterface(ao.Carto.IGeoFeatureLayer).Renderer = r.QueryInterface(ao.Carto.IFeatureRenderer)
    return capa


def grupo(ao, nombre, capas, visible=True):
    g = crear(ao.Carto.GroupLayer, ao.Carto.IGroupLayer)
    for c in capas:
        g.Add(c.QueryInterface(ao.Carto.ILayer))
    capa = g.QueryInterface(ao.Carto.ILayer)
    capa.Name = nombre
    capa.Visible = visible
    return capa


def guardar_lyr(ao, capa, ruta):
    lf = crear(ao.Carto.LayerFile, ao.Carto.ILayerFile)
    lf.New(ruta)
    lf.ReplaceContents(capa)
    lf.Save()
    lf.Close()


# ---------------------------------------------------------------- datos
def anillo(cx, cy, superficie, fase, n=600):
    """Contorno irregular y repetible (sin azar) de area parecida a `superficie`."""
    r0 = math.sqrt(superficie / math.pi)
    pts = []
    for i in range(n):
        a = -2 * math.pi * i / n
        r = r0 * (1 + 0.22 * math.sin(3 * a + fase) + 0.08 * math.sin(11 * a + 2 * fase) + 0.02 * math.sin(47 * a))
        pts.append((cx + r * math.cos(a), cy + r * math.sin(a)))
    return pts + pts[:1]


def shapefile(arcpy, ruta, tipo, campos, filas):
    """filas: [(anillo, [valores])]. Sin el campo Id que anade CreateFeatureclass: las pruebas
    buscan el primer campo numerico y una capa SIN Id."""
    arcpy.CreateFeatureclass_management(os.path.dirname(ruta), os.path.basename(ruta), tipo,
                                        spatial_reference=arcpy.SpatialReference(25830))
    for nombre, clase, prec, esc, largo in campos:
        arcpy.AddField_management(ruta, nombre, clase, prec, esc, largo)
    arcpy.DeleteField_management(ruta, "Id")
    with arcpy.da.InsertCursor(ruta, ["SHAPE@"] + [c[0] for c in campos]) as cur:
        for pts, valores in filas:
            geo = arcpy.Polygon(arcpy.Array([arcpy.Point(x, y) for x, y in pts]), arcpy.SpatialReference(25830))
            cur.insertRow([geo] + list(valores))


def lyr_de(arcpy, fuente, destino, raster=False):
    nombre = "tmp_" + os.path.splitext(os.path.basename(destino))[0]
    (arcpy.MakeRasterLayer_management if raster else arcpy.MakeFeatureLayer_management)(fuente, nombre)
    arcpy.SaveToLayerFile_management(nombre, destino, "ABSOLUTE")
    arcpy.Delete_management(nombre)


def bmp(ruta, ancho, alto, pixel):
    """BMP de 24 bits sin dependencias. pixel(x, y) -> (r, g, b)."""
    relleno_fila = b"\0" * ((4 - ancho * 3 % 4) % 4)
    filas = []
    for y in range(alto - 1, -1, -1):
        filas.append(b"".join(struct.pack("BBB", *pixel(x, y)[::-1]) for x in range(ancho)) + relleno_fila)
    datos = b"".join(filas)
    with open(ruta, "wb") as fh:
        fh.write(struct.pack("<2sIHHI", b"BM", 54 + len(datos), 0, 0, 54))
        fh.write(struct.pack("<IiiHHIIiiII", 40, ancho, alto, 1, 24, 0, len(datos), 3780, 3780, 0, 0))
        fh.write(datos)


def datos_vectoriales(arcpy, raiz):
    vec = os.path.join(raiz, u"vectorial", NOMBRE_VEC + u".shp")
    filas, cuenta = [], {}
    for i, (mun, sup, voc) in enumerate(FILAS):
        cuenta[mun] = cuenta.get(mun, 0) + 1
        cx, cy = 575000 + 18000 * (i % 6), 4178000 + 20000 * (i // 6)
        filas.append((anillo(cx, cy, sup, i * 0.7),
                      [mun, u"%02d" % cuenta[mun], u"Paraje de prueba %02d" % (i + 1), sup, voc]))
    campos = [("Municipio", "TEXT", None, None, 254), ("Codigo", "TEXT", None, None, 80),
              ("Nombre", "TEXT", None, None, 50), ("Superficie", "DOUBLE", 13, 3, None),
              ("Vocacion", "TEXT", None, None, 100)]
    shapefile(arcpy, vec, "POLYGON", campos, filas)

    montes = os.path.join(raiz, u"base", u"montes.shp")
    shapefile(arcpy, montes, "POLYGON", [("Nombre", "TEXT", None, None, 50)],
              [(anillo(584000 + 18000 * i, 4188000 + 20000 * (i % 3), 9e6 + 4e6 * i, i + 0.3), [u"Monte %d" % (i + 1)])
               for i in range(5)])
    # Solo existe mientras se monta el documento: al borrarla quedan las capas rotas de origen.
    perdida = os.path.join(raiz, u"base", u"perdida.shp")
    shapefile(arcpy, perdida, "POLYGON", [("Nombre", "TEXT", None, None, 50)],
              [(anillo(600000, 4200000, 5e6, 0.1), [u"Perdida"])])
    # Vacia y CON Id: la capa de origen de set_labels(copiar_de).
    arcpy.CreateFeatureclass_management(os.path.join(raiz, u"vectorial"), "puntos_rds.shp", "POINT",
                                        spatial_reference=arcpy.SpatialReference(25830))
    return vec, montes, perdida


def datos_raster(arcpy, raiz):
    import numpy
    y, x = numpy.mgrid[0:660, 0:900]
    bandas = numpy.array([40 + 215.0 * x / 899, 40 + 215.0 * y / 659,
                          147 + 107 * numpy.sin(x / 60.0) * numpy.cos(y / 45.0)]).astype("uint8")
    tif = os.path.join(raiz, u"raster", u"real_NUEVO.tif")
    arcpy.NumPyArrayToRaster(bandas, arcpy.Point(0, 0), 1 / 96.0, 1 / 96.0).save(tif)
    arcpy.CalculateStatistics_management(tif)

    y, x = numpy.mgrid[0:300, 0:400]
    vis = ((numpy.sin(x / 35.0) + numpy.cos(y / 28.0)) > 0.4).astype("uint8")
    vis += ((numpy.sin(x / 22.0) * numpy.cos(y / 31.0)) > 0.3).astype("uint8")
    vis[(x - 200) ** 2 + (y - 150) ** 2 > 190 ** 2] = 255
    ras = arcpy.NumPyArrayToRaster(vis, arcpy.Point(600000, 4200000), 2, 2, 255)
    vis_tif = os.path.join(raiz, u"visibilidad", u"visibilidad_012.tif")
    ras.save(vis_tif)
    arcpy.DefineProjection_management(vis_tif, arcpy.SpatialReference(25830))
    arcpy.CalculateStatistics_management(vis_tif)
    arcpy.BuildRasterAttributeTable_management(vis_tif, "Overwrite")
    return vis_tif


def lyr_de_visibilidad(arcpy, ao, raiz, vis_tif):
    """El .lyr de valores unicos y el de GRUPO (grupo con dos subgrupos)."""
    lyr = os.path.join(raiz, u"visibilidad", u"visibilidad_012.lyr")
    lyr_de(arcpy, vis_tif, lyr, raster=True)
    r = crear(ao.Carto.RasterUniqueValueRenderer, ao.Carto.IRasterUniqueValueRenderer)
    capa = capa_de(ao, lyr, u"Visibilidad acumulada")
    rl = capa.QueryInterface(ao.Carto.IRasterLayer)
    rr = r.QueryInterface(ao.Carto.IRasterRenderer)
    rr.Raster = rl.Raster
    r.HeadingCount = 1
    r.Heading[0] = u""
    r.ClassCount[0] = 2
    r.Field = u"Value"
    for i, (valor, rotulo, color) in enumerate(((1, u"una", (255, 176, 0)), (2, u"las dos", (122, 0, 0)))):
        r.AddValue(0, i, valor)
        r.Label[0, i] = rotulo
        r.Symbol[0, i] = relleno(ao, color, linea(ao, color, 0)).QueryInterface(ao.Display.ISymbol)
    rr.Update()
    rl.Renderer = rr
    os.remove(lyr)
    guardar_lyr(ao, capa, lyr)
    subs = [grupo(ao, n, [capa_de(ao, lyr, n + u" " + s, False) for s in (u"oeste", u"este", u"acumulado")])
            for n in (u"Sin pantallas", u"Con pantallas")]
    guardar_lyr(ao, grupo(ao, u"Grupo de visibilidad", subs), os.path.join(raiz, u"visibilidad", u"grupo.lyr"))


# ---------------------------------------------------------------- el documento
def documento_nuevo(ao, ruta):
    d = crear(ao.Carto.MapDocument, ao.Carto.IMapDocument)
    d.New(ruta)
    return d


def elementos(ao, layout):
    gc = layout.QueryInterface(ao.Carto.IGraphicsContainer)
    gc.Reset()
    out = []
    while True:
        e = gc.Next()
        if not e:
            return out
        out.append(e)


def marco_del_mapa(ao, layout):
    for e in elementos(ao, layout):
        try:
            return e.QueryInterface(ao.Carto.IMapFrame)
        except Exception:
            pass
    raise RuntimeError("el documento nuevo no trae marco de datos")


def poner_maplex(ao, mapa):
    mapa.AnnotationEngine = crear(ao.Maplex.MaplexAnnotateMap, ao.Carto.IAnnotateMap)
    # La lectura es lo que hace que se guarde (ver la cabecera): no quitarla.
    return mapa.QueryInterface(ao.Carto.IMapOverposter).OverposterProperties


def colocar(elem, ao, geometria, nombre=u""):
    e = elem.QueryInterface(ao.Carto.IElement)
    e.Geometry = geometria.QueryInterface(ao.Geometry.IGeometry)
    e.QueryInterface(ao.Carto.IElementProperties).Name = nombre
    return e


def texto(ao, contenido, x, y, tamano=9):
    s = crear(ao.Display.TextSymbol, ao.Display.ITextSymbol)
    s.Size = tamano
    t = crear(ao.Carto.TextElement, ao.Carto.ITextElement)
    t.Text = contenido
    t.Symbol = s
    p = crear(ao.Geometry.Point, ao.Geometry.IPoint)
    p.PutCoords(x, y)
    return colocar(t, ao, p)


def rectangulo(ao, x0, y0, x1, y1):
    e = crear(ao.Carto.RectangleElement, ao.Carto.IFillShapeElement)
    e.Symbol = relleno(ao, (255, 255, 255), linea(ao, (0, 0, 0), 0.5))
    return colocar(e, ao, envolvente(ao, x0, y0, x1, y1))


def imagen(ao, fichero, x0, y0, x1, y1, nombre=u""):
    p = crear(ao.Carto.BmpPictureElement, ao.Carto.IPictureElement)
    p.ImportPictureFromFile(fichero)
    p.SavePictureInDocument = True
    p.MaintainAspectRatio = False
    return colocar(p, ao, envolvente(ao, x0, y0, x1, y1), nombre)


def accesorio(ao, marco, progid, caja, nombre):
    """Leyenda, norte o escala ligados al marco de datos."""
    uid = crear(ao.System.UID, ao.System.IUID)
    uid.Value = progid
    sf = marco.CreateSurroundFrame(uid, None)
    return sf.MapSurround, colocar(sf, ao, envolvente(ao, *caja), nombre)


def con_rutas_relativas(arcpy, previo, destino):
    """IMapDocument.Save(True) responde UsesRelativePaths = True y arcpy lee el mismo fichero como
    rutas absolutas (2026-12-16). La copia de arcpy lo deja relativo para los dos y conserva
    Maplex. Solo vale porque estos documentos NO tienen marcos OLE."""
    m = arcpy.mapping.MapDocument(previo)
    m.relativePaths = True
    m.saveACopy(destino)
    del m
    os.remove(previo)


def montar_plantilla(arcpy, ao, raiz, lyrs):
    ruta = os.path.join(raiz, u"documentos", u"plantilla_sintetica.mxd")
    previo = os.path.join(raiz, u"documentos", u"_previo.mxd")
    d = documento_nuevo(ao, previo)
    layout = d.PageLayout
    layout.Page.Units = 8  # esriCentimeters
    layout.Page.PutCustomSize(42, 29.7)
    gc = layout.QueryInterface(ao.Carto.IGraphicsContainer)
    marco = marco_del_mapa(ao, layout)
    mapa = marco.Map
    mapa.Name = u"PLANO"
    colocar(marco, ao, envolvente(ao, 1, 3, 41, 29), u"PLANO")
    poner_maplex(ao, mapa)

    negro, gris = linea(ao, (0, 0, 0), 0.4), linea(ao, (110, 110, 110), 1)

    def rotulada(capa, campo):
        g = capa.QueryInterface(ao.Carto.IGeoFeatureLayer)
        g.DisplayField = campo
        g.DisplayAnnotation = True
        return capa

    multi = crear(ao.Display.MultiLayerFillSymbol, ao.Display.IMultiLayerFillSymbol)
    trama = crear(ao.Display.LineFillSymbol, ao.Display.ILineFillSymbol)
    trama.Angle, trama.Separation, trama.LineSymbol = 45, 6, linea(ao, (0, 90, 160), 0.8)
    multi.AddLayer(trama.QueryInterface(ao.Display.IFillSymbol))
    multi.AddLayer(relleno(ao, (205, 230, 245), linea(ao, (0, 90, 160), 1)))
    borde = crear(ao.Display.MultiLayerLineSymbol, ao.Display.IMultiLayerLineSymbol)
    borde.AddLayer(linea(ao, (0, 120, 60), 3))
    borde.AddLayer(linea(ao, (190, 235, 200), 1.2))

    sin_clases = capa_de(ao, lyrs["montes"], u"Sin clases")
    uv = crear(ao.Carto.UniqueValueRenderer, ao.Carto.IUniqueValueRenderer)
    uv.FieldCount = 1
    uv.Field[0] = u"Nombre"
    sin_clases.QueryInterface(ao.Carto.IGeoFeatureLayer).Renderer = uv.QueryInterface(ao.Carto.IFeatureRenderer)

    con_relleno = simple(ao, capa_de(ao, lyrs["montes"], u"Relleno multicapa"),
                         multi.QueryInterface(ao.Display.IFillSymbol))
    con_borde = simple(ao, capa_de(ao, lyrs["montes"], u"Borde multicapa"),
                       relleno(ao, (235, 250, 238), borde.QueryInterface(ao.Display.ILineSymbol)))
    guia = rotulada(simple(ao, capa_de(ao, lyrs["montes"], u"Guia", False), relleno(ao, (255, 255, 255), negro)), u"Nombre")
    montes = rotulada(simple(ao, capa_de(ao, lyrs["montes"], u"Montes"), relleno(ao, (214, 230, 190), gris)), u"Nombre")
    rotas = [capa_de(ao, lyrs["perdida"], u"Rota de origen %d" % i, i == 1) for i in (1, 2, 3)]
    pilas = [grupo(ao, u"Plano %02d" % (n + 1),
                   [capa_de(ao, lyrs["vec"], u"Capa de relleno %03d" % (n * 12 + k + 1)) for k in range(12)], False)
             for n in range(N_RELLENO // 12)]
    raices = pilas + [grupo(ao, u"Rotas", rotas[1:], False), rotas[0],
                      grupo(ao, u"Grupo A", [grupo(ao, u"Grupo B", [sin_clases, con_borde, con_relleno])]),
                      montes, guia]
    for capa in raices:
        mapa.AddLayer(capa)
        mapa.MoveLayer(capa, 0)

    # Segundo marco, con el motor estandar: lo necesitan las pruebas de 'data_frame'.
    mapa2 = crear(ao.Carto.Map, ao.Carto.IMap)
    mapa2.Name = u"Situacion"
    mapa2.AddLayer(simple(ao, capa_de(ao, lyrs["montes"], u"Montes"), relleno(ao, (214, 230, 190), gris)))
    mapa2.AddLayer(simple(ao, capa_de(ao, lyrs["vec"], u"Parajes"), relleno(ao, (245, 225, 180), negro)))
    marco2 = crear(ao.Carto.MapFrame, ao.Carto.IMapFrame)
    marco2.Map = mapa2
    gc.AddElement(colocar(marco2, ao, envolvente(ao, 30.9, 20.9, 40.9, 28.9), u"Situacion"), 0)

    for caja in ((1, 0.3, 20.7, 2.3), (20.7, 0.3, 29.4, 2.3), (29.4, 0.3, 41, 2.3)):
        gc.AddElement(rectangulo(ao, *caja), 0)
    logo = os.path.join(raiz, u"base", u"logo.bmp")
    sello = os.path.join(raiz, u"base", u"sello.bmp")
    cajetin = crear(ao.Carto.GroupElement, ao.Carto.IGroupElement)
    for e in (imagen(ao, logo, 1.2, 0.5, 3.4, 2.1, u"LOGO_PRUEBA"), texto(ao, u"REDACTOR", 16, 1.9),
              texto(ao, u"DIRECCI\xd3N", 20, 1.9), texto(ao, u"Fdo.: Persona de Prueba", 16, 0.6)):
        cajetin.AddElement(e)
    gc.AddElement(colocar_grupo(ao, cajetin, u"Cajetin"), 0)
    gc.AddElement(imagen(ao, sello, 4, 0.5, 6, 2.1), 0)
    for contenido, x, y in ((u"PLANO DE PRUEBAS DE REGRESI\xd3N", 21, 1.5), (u"TITULO DEL PLANO", 30, 1.9),
                            (u"ESCALA", 36, 1.9), (u"FECHA:", 38, 1.2), (u"DICIEMBRE 2026", 38.5, 0.6),
                            (u"1 DE 1", 39.5, 1.6), (u"2", 40.5, 1.9)):
        gc.AddElement(texto(ao, contenido, x, y), 0)

    s, e = accesorio(ao, marco, "esriCarto.Legend", (32, 3.3, 40.5, 12), u"Leyenda")
    ley = s.QueryInterface(ao.Carto.ILegend2)
    ley.AutoAdd = True
    ley.ClearItems()
    for capa in (guia, montes, sin_clases, con_borde, con_relleno, rotas[0]):
        item = crear(ao.Carto.HorizontalLegendItem, ao.Carto.ILegendItem)
        item.Layer = capa
        ley.AddItem(item)
    gc.AddElement(e, 0)
    gc.AddElement(accesorio(ao, marco, "esriCarto.MarkerNorthArrow", (36.8, 0.6, 37.8, 1.7), u"North Arrow")[1], 0)
    gc.AddElement(accesorio(ao, marco, "esriCarto.ScaleText", (34.5, 0.6, 36.5, 1.1), u"Scale Text")[1], 0)

    mapa.QueryInterface(ao.Carto.IActiveView).Extent = envolvente(ao, 572000, 4175500, 584000, 4183300)
    mapa2.QueryInterface(ao.Carto.IActiveView).Extent = envolvente(ao, 560000, 4160000, 680000, 4256000)
    vista = layout.QueryInterface(ao.Carto.IActiveView)
    vista.FocusMap = mapa
    # Sin ReplaceContents el documento se guarda con un solo mapa en su lista.
    d.ReplaceContents(layout.QueryInterface(ao.Carto.IMxdContents))
    d.SetActiveView(vista)
    d.Save(True, False)
    d.Close()
    con_rutas_relativas(arcpy, previo, ruta)
    return ruta


def colocar_grupo(ao, g, nombre):
    e = g.QueryInterface(ao.Carto.IElement)
    e.QueryInterface(ao.Carto.IElementProperties).Name = nombre
    return e


def montar_atlas(arcpy, ao, raiz, vec):
    """El documento del atlas, SIN activar: Data Driven Pages no esta en ArcObjects ni se puede
    encender con arcpy. Se activa a mano en la barra (ver generar_fixtures.py)."""
    fondo, indice = [os.path.join(raiz, u"ddp", n) for n in (u"fondo.shp", u"indice.shp")]
    arcpy.CopyFeatures_management(vec, fondo)
    arcpy.GridIndexFeatures_cartography(indice, fondo, "INTERSECTFEATURE", "NO_USEPAGEUNIT", "#",
                                        "60000 Meters", "45000 Meters", "560000 4160000", 2, 2)
    previo = os.path.join(raiz, u"ddp", u"_previo.mxd")
    d = documento_nuevo(ao, previo)
    mapa = marco_del_mapa(ao, d.PageLayout).Map
    for shp, nombre in ((fondo, u"fondo"), (indice, u"indice")):
        lyr = os.path.join(raiz, u"ddp", nombre + u"_tmp.lyr")
        lyr_de(arcpy, shp, lyr)
        capa = capa_de(ao, lyr, nombre)
        if nombre == u"indice":
            simple(ao, capa, relleno_hueco(ao))
        mapa.AddLayer(capa)
        os.remove(lyr)
    d.SetActiveView(d.PageLayout.QueryInterface(ao.Carto.IActiveView))
    d.Save(True, False)
    d.Close()
    con_rutas_relativas(arcpy, previo, os.path.join(raiz, u"ddp", u"atlas_sin_activar.mxd"))


def relleno_hueco(ao):
    s = crear(ao.Display.SimpleFillSymbol, ao.Display.ISimpleFillSymbol)
    s.Style = 1
    s.Outline = linea(ao, (200, 0, 0), 1)
    return s.QueryInterface(ao.Display.IFillSymbol)


def generar_datos(raiz):
    import arcpy
    arcpy.env.overwriteOutput = False
    arcpy.env.addOutputsToMap = False
    ao = AO(os.path.join(arcpy.GetInstallInfo()["InstallDir"], "com"))
    crear(ao.System.AoInitialize, ao.System.IAoInitialize).Initialize(60)
    for c in (u"raster", u"vectorial", u"visibilidad", u"documentos", u"base", u"ddp"):
        os.makedirs(os.path.join(raiz, c))
    vec, montes, perdida = datos_vectoriales(arcpy, raiz)
    di("datos vectoriales")
    vis_tif = datos_raster(arcpy, raiz)
    lyr_de_visibilidad(arcpy, ao, raiz, vis_tif)
    di("rasteres y .lyr")
    bmp(os.path.join(raiz, u"base", u"logo.bmp"), 220, 160,
        lambda x, y: (200, 30, 40) if (x - 110) ** 2 + (y - 80) ** 2 < 4900 else (245, 245, 245 - y // 2))
    bmp(os.path.join(raiz, u"base", u"sello.bmp"), 200, 160,
        lambda x, y: (30, 80, 160) if (x // 20 + y // 20) % 2 else (255, 255, 255))
    lyrs = {}
    for clave, shp in (("vec", vec), ("montes", montes), ("perdida", perdida)):
        lyrs[clave] = os.path.join(raiz, u"base", clave + u"_tmp.lyr")
        lyr_de(arcpy, shp, lyrs[clave])
    ruta = montar_plantilla(arcpy, ao, raiz, lyrs)
    montar_atlas(arcpy, ao, raiz, vec)
    for f in lyrs.values():
        os.remove(f)
    arcpy.Delete_management(perdida)
    di("documentos")
    comprobar_plantilla(arcpy, ao, ruta)


def comprobar_plantilla(arcpy, ao, ruta):
    """Lo que las regresiones dan por hecho, leido REABRIENDO el fichero guardado."""
    d = crear(ao.Carto.MapDocument, ao.Carto.IMapDocument)
    d.Open(ruta, "")
    motores = dict((d.Map[i].Name, "Maplex" in d.Map[i].AnnotationEngine.Name) for i in range(d.MapCount))
    d.Close()
    m = arcpy.mapping.MapDocument(ruta)
    marcos = arcpy.mapping.ListDataFrames(m)
    capas = arcpy.mapping.ListLayers(m, "", m.activeDataFrame)
    ley = arcpy.mapping.ListLayoutElements(m, "LEGEND_ELEMENT")
    textos = arcpy.mapping.ListLayoutElements(m, "TEXT_ELEMENT")
    imagenes = arcpy.mapping.ListLayoutElements(m, "PICTURE_ELEMENT")
    condiciones = [
        ("dos marcos de datos", len(marcos) == 2), ("PLANO activo y Maplex solo en el",
         m.activeDataFrame.name == "PLANO" and motores == {u"PLANO": True, u"Situacion": False}),
        ("rutas relativas", m.relativePaths), ("vista de composicion", m.activeView == "PAGE_LAYOUT"),
        ("mas de 100 capas", len(capas) > 100), ("tres capas rotas de origen", len([c for c in capas if c.isBroken]) == 3),
        ("leyenda con AutoAdd y 6 entradas", len(ley) == 1 and ley[0].autoAdd and len(ley[0].listLegendItemLayers()) == 6),
        ("textos", len(textos) == 10), ("dos imagenes, una LOGO_PRUEBA", sorted(i.name for i in imagenes) == ["", "LOGO_PRUEBA"]),
        ("pagina de 42 x 29,7", abs(m.pageSize.width - 42) < 0.01 and abs(m.pageSize.height - 29.7) < 0.01)]
    di("marcos %s, activo %s, relativas %s" % ([x.name for x in marcos], m.activeDataFrame.name, m.relativePaths))
    di("capas %d, rotas %d, motores %s, textos %d, escala %.0f" % (
        len(capas), len([c for c in capas if c.isBroken]), motores, len(textos), m.activeDataFrame.scale))
    # Las rutas relativas, medidas y no leidas de la casilla: el arbol entero se puede mover, el
    # .mxd suelto no.
    tmp = tempfile.mkdtemp(prefix="fixtures_")
    raiz = os.path.dirname(os.path.dirname(ruta))
    for c in (u"base", u"vectorial", u"documentos"):
        shutil.copytree(os.path.join(raiz, c), os.path.join(tmp, u"a", u"b", c), ignore=shutil.ignore_patterns("*.lock"))
    suelto = os.path.join(tmp, u"suelto.mxd")
    shutil.copyfile(ruta, suelto)

    def rotas(f):
        doc = arcpy.mapping.MapDocument(f)
        return len([c for c in arcpy.mapping.ListLayers(doc, "", arcpy.mapping.ListDataFrames(doc, "PLANO")[0]) if c.isBroken])
    n_arbol, n_suelto = rotas(os.path.join(tmp, u"a", u"b", u"documentos", os.path.basename(ruta))), rotas(suelto)
    di("rotas al mover el arbol %d, al copiar solo el .mxd %d" % (n_arbol, n_suelto))
    condiciones.append(("mover el arbol no rompe capas y copiar el .mxd si", n_arbol == 3 and n_suelto > 100))
    shutil.rmtree(tmp, ignore_errors=True)
    malas = [n for n, bien in condiciones if not bien]
    if malas:
        raise RuntimeError("la plantilla generada no cumple: " + ", ".join(malas))


# ---------------------------------------------------------------- el marco OLE (ArcMap abierto)
user32 = ctypes.WinDLL("user32")
ENUM = ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)
user32.GetDlgItem.restype = wintypes.HWND
user32.GetDlgItem.argtypes = [wintypes.HWND, ctypes.c_int]
user32.SendMessageW.argtypes = [wintypes.HWND, wintypes.UINT, wintypes.WPARAM, ctypes.c_wchar_p]
user32.PostMessageW.argtypes = [wintypes.HWND, wintypes.UINT, wintypes.WPARAM, wintypes.LPARAM]
# Ids de oledlg.h, iguales en cualquier idioma.
DESDE_ARCHIVO, RUTA, ACEPTAR = 2101, 2107, 1
CLASE_MARCO_OLE = "{f6705e85-523b-11d1-86e7-0000f8751720}"
CLSID_MARCO_OLE = uuid.UUID(CLASE_MARCO_OLE).bytes_le
BM_CLICK, WM_SETTEXT, WM_COMMAND = 0x00F5, 0x000C, 0x0111


def dialogo_insertar(pid):
    hallados = []

    def mirar(h, _):
        p = wintypes.DWORD()
        user32.GetWindowThreadProcessId(h, ctypes.byref(p))
        if p.value == pid and user32.IsWindowVisible(h) and user32.GetDlgItem(h, DESDE_ARCHIVO):
            hallados.append(h)
        return True
    user32.EnumWindows(ENUM(mirar), 0)
    return hallados[0] if hallados else None


def conducir(pid, fichero, pasos):
    for _ in range(60):
        time.sleep(0.5)
        h = dialogo_insertar(pid)
        if h:
            break
    else:
        pasos.append("el dialogo Insertar objeto no ha salido")
        return
    user32.PostMessageW(user32.GetDlgItem(h, DESDE_ARCHIVO), BM_CLICK, 0, 0)
    time.sleep(1)
    user32.SendMessageW(user32.GetDlgItem(h, RUTA), WM_SETTEXT, 0, fichero)
    # El primer Aceptar se puede perder mientras el dialogo averigua el tipo del fichero.
    for intento in range(20):
        time.sleep(1.5)
        if dialogo_insertar(pid) != h:
            pasos.append("dialogo aceptado al intento %d" % intento)
            return
        user32.PostMessageW(h, WM_COMMAND, ACEPTAR, user32.GetDlgItem(h, ACEPTAR) or 0)


def con_arcmap(arcpy, ao, mxd, accion):
    """Abre `mxd` en un ArcMap propio, llama a accion(app, doc, pid), lo guarda ArcMap y se cierra."""
    rot = crear(ao.Framework.AppROT, ao.Framework.IAppROT)
    if rot.Count:
        raise RuntimeError("hay un ArcMap abierto: cierralo, esta parte abre y cierra el suyo")
    exe = os.path.join(arcpy.GetInstallInfo()["InstallDir"], "bin", "ArcMap.exe")
    proc = subprocess.Popen([exe, mxd.encode("mbcs")])
    nombre = os.path.basename(mxd)
    app = None
    for _ in range(90):
        time.sleep(2)
        if rot.Count and nombre in rot.Item[0].Caption:
            app = rot.Item[0]
            break
    if app is None:
        raise RuntimeError("ArcMap (pid %d) no ha llegado a abrir %s" % (proc.pid, mxd))
    time.sleep(8)
    accion(app, app.Document.QueryInterface(ao.ArcMapUI.IMxDocument), proc.pid)
    app.SaveDocument(mxd)
    time.sleep(2)
    app.Shutdown()
    del app
    for _ in range(60):
        if proc.poll() is not None:
            return
        time.sleep(1)
    raise RuntimeError("%s guardado, pero ArcMap (pid %d) sigue abierto" % (nombre, proc.pid))


def generar_con_arcmap(raiz):
    import arcpy
    ao = AO(os.path.join(arcpy.GetInstallInfo()["InstallDir"], "com"))
    crear(ao.System.AoInitialize, ao.System.IAoInitialize).Initialize(60)

    # La plantilla, vuelta a guardar por ArcMap. Lo que se guarda desde fuera va en otro stream
    # («Mx Document») y, al abrirlo, la 2.20.1 da su ruta como null: open_mxd no termina. Un plano
    # normal lo ha guardado ArcMap, y eso es lo que tienen que ver las regresiones.
    plantilla = os.path.join(raiz, u"documentos", u"plantilla_sintetica.mxd")
    con_arcmap(arcpy, ao, plantilla, lambda app, doc, pid: None)
    di("plantilla guardada por ArcMap")

    destino = os.path.join(raiz, u"documentos", u"marco_ole.mxd")
    d = documento_nuevo(ao, destino)
    d.SetActiveView(d.PageLayout.QueryInterface(ao.Carto.IActiveView))
    d.Save(True, False)
    d.Close()
    doc_word = os.path.join(raiz, u"base", u"tablas.doc")
    shutil.copyfile(os.path.join(AQUI, "fixtures", "word97", "t4_texto_y_dos_tablas.doc"), doc_word)

    def insertar_objeto(app, doc, pid):
        doc.ActiveView = doc.PageLayout.QueryInterface(ao.Carto.IActiveView)
        uid = crear(ao.System.UID, ao.System.IUID)
        # Por el menu: CommandBars.Find con el GUID del comando lo encuentra y no abre el dialogo.
        uid.Value = "esriArcMapUI.MxInsertMenu"
        menu = app.Document.CommandBars.Find(uid, False, False).QueryInterface(ao.Framework.ICommandBar)
        insertar = [menu.Item[i] for i in range(menu.Count) if menu.Item[i].Name == "Insert_Object"][0]
        pasos = []
        hilo = threading.Thread(target=conducir, args=(pid, doc_word, pasos))
        hilo.start()
        insertar.Execute()
        hilo.join()
        di("; ".join(pasos))
        # El dialogo se cierra antes de que el marco exista: ArcMap arranca Word entre medias.
        # Mirar una sola vez daba un fallo falso (2026-12-16).
        for _ in range(30):
            clases = [str(e.QueryInterface(comtypes.persist.IPersist).GetClassID()).lower()
                      for e in elementos(ao, doc.PageLayout)]
            if CLASE_MARCO_OLE in clases:
                return
            time.sleep(1)
        raise RuntimeError("el layout no tiene marco OLE: %s" % clases)

    con_arcmap(arcpy, ao, destino, insertar_objeto)
    with open(destino, "rb") as fh:
        if CLSID_MARCO_OLE not in fh.read():
            raise RuntimeError("el documento guardado no lleva el marco OLE")
    di("documento con marco OLE guardado por ArcMap")
    comprobar_plantilla(arcpy, ao, plantilla)  # ya sin ArcMap: nada se ha perdido al guardarla


if __name__ == "__main__":
    orden, carpeta = sys.argv[1], sys.argv[2].decode("mbcs")
    {"datos": generar_datos, "arcmap": generar_con_arcmap}[orden](carpeta)
