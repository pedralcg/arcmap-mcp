# -*- coding: utf-8 -*-
"""generar_fixture_borde_nulo.py  --  Rehace tests/fixtures/borde_nulo_color_negro.lyr.

H-05 de la revision del 2026-12-09, el simetrico del issue #8 en el borde: un relleno
solido con su Outline = SimpleLine de Style = esriSLSNull y un Color RGB 0,0,0 VIVO. El
add-in fabrica bordes asi en los simbolos de raster. Antes, `edit_symbol(color_borde=...)`
respondia ok y el borde seguia sin dibujarse, y la lectura informaba el color negro.

Mismo metodo y mismo origen que generar_fixture_hueco.py (lee su docstring): Python 2.7 de
ArcGIS con comtypes, lanzado desde `execute_arcpy` (usar_documento=False) con

    import sys
    sys.argv = ["x", u"<origen.lyr>", u"<destino.lyr>"]
    execfile(r"<repo>\\tests\\generar_fixture_borde_nulo.py", {"__name__": "__main__"})

Al final reabre el .lyr y comprueba la condicion leyendo ArcObjects. Imprime CONDICION_OK o
CONDICION_FALLA.
"""
import os
import sys

import comtypes.client as cc

COM = r"C:\Program Files (x86)\ArcGIS\Desktop10.5\com"


def mod(n):
    return cc.GetModule(os.path.join(COM, n + ".olb"))


sysm = mod("esriSystem")
carto = mod("esriCarto")
disp = mod("esriDisplay")

ao = cc.CreateObject(sysm.AoInitialize, interface=sysm.IAoInitialize)
print("licencia", ao.Initialize(60))

origen, salida = [a.decode("mbcs") if isinstance(a, str) else a for a in sys.argv[1:3]]

lf = cc.CreateObject(carto.LayerFile, interface=carto.ILayerFile)
lf.Open(origen)
capa = lf.Layer
lf.Close()


def rgb(r, g, b):
    c = cc.CreateObject(disp.RgbColor, interface=disp.IRgbColor)
    c.Red, c.Green, c.Blue = r, g, b
    c.QueryInterface(disp.IColor).NullColor = False
    return c.QueryInterface(disp.IColor)


borde = cc.CreateObject(disp.SimpleLineSymbol, interface=disp.ISimpleLineSymbol)
borde.Style = 5  # esriSLSNull
borde.Color = rgb(0, 0, 0)
borde.Width = 1.0
sym = cc.CreateObject(disp.SimpleFillSymbol, interface=disp.ISimpleFillSymbol)
sym.Style = 0  # esriSFSSolid
sym.Color = rgb(255, 200, 0)
sym.Outline = borde.QueryInterface(disp.ILineSymbol)

ren = cc.CreateObject(carto.SimpleRenderer, interface=carto.ISimpleRenderer)
ren.Symbol = sym.QueryInterface(disp.ISymbol)
capa.QueryInterface(carto.IGeoFeatureLayer).Renderer = ren.QueryInterface(carto.IFeatureRenderer)
capa.Name = u"borde_nulo_color_negro"

if os.path.exists(salida):
    os.remove(salida)
lf = cc.CreateObject(carto.LayerFile, interface=carto.ILayerFile)
lf.New(salida)
lf.ReplaceContents(capa)
lf.Save()
lf.Close()

lf2 = cc.CreateObject(carto.LayerFile, interface=carto.ILayerFile)
lf2.Open(salida)
r2 = lf2.Layer.QueryInterface(carto.IGeoFeatureLayer).Renderer.QueryInterface(carto.ISimpleRenderer)
s2 = r2.Symbol.QueryInterface(disp.ISimpleFillSymbol)
o2 = s2.Outline.QueryInterface(disp.ISimpleLineSymbol)
c2 = o2.Color
print("Outline.Style", o2.Style, "NullColor", c2.NullColor)
lf2.Close()
ok = o2.Style == 5 and not c2.NullColor
print("CONDICION_OK" if ok else "CONDICION_FALLA")
