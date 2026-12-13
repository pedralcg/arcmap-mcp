# -*- coding: utf-8 -*-
"""
fixtures_regresion.py  ──  Dónde están los datos de las regresiones manuales y si están todos.

Las regresiones en vivo y de disco necesitan datos que NO van en el repo: el repo es
público, y el documento de pruebas es copia de un plano real. Hasta la 2.20.0 vivían
sueltos en `C:\\temp`, junto a las salidas, y el 2026-12-13 una limpieza de `C:\\temp` se
llevó el ráster de pruebas (T-10, revisión 2026-12-09).

Ahora viven en UNA carpeta que nada limpia, por defecto al lado del repo
(`..\\arcmap-mcp-fixtures`), o donde diga `ARCMAP_REGRESION_FIXTURES`:

    raster\\real_NUEVO.tif                     ráster clasificable (con su .aux.xml)
    vectorial\\Áreas Naturales de Interés Turístico.shp   24 polígonos, campos Municipio,
                                                Superficie, Vocacion, Nombre, Codigo
    visibilidad\\Vis_plataformas_acumulado_sin_pantalla.tif / .lyr, 05_Analisis_de_visibilidad.lyr
    documentos\\maplex_ligero.mxd               documento de pruebas: Maplex, leyenda AutoAdd
    documentos\\ole_P09_copia.mxd               un plano con marcos OLE (negativa de disco)

Las SALIDAS siguen en `C:\\temp\\arcmap-mcp-regresion`: se pueden borrar enteras sin perder
nada.

    python tests/fixtures_regresion.py              comprueba que está todo
    python tests/fixtures_regresion.py --registrar  apunta tamaño y SHA-256 de cada fichero

Con el registro hecho, la comprobación también detecta un fichero cambiado (una regresión
que escribió donde no debía, o una copia a medias).
"""
import hashlib
import io
import json
import os
import sys

RAIZ_REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
FIXTURES = os.environ.get("ARCMAP_REGRESION_FIXTURES") or os.path.join(
    os.path.dirname(RAIZ_REPO), "arcmap-mcp-fixtures")
SALIDAS = os.path.join("C:" + os.sep, "temp", "arcmap-mcp-regresion")
REGISTRO = os.path.join(FIXTURES, "registro.json")

RASTER = os.path.join(FIXTURES, "raster", "real_NUEVO.tif")
VEC = os.path.join(FIXTURES, "vectorial", u"Áreas Naturales de Interés Turístico.shp")
VIS_DIR = os.path.join(FIXTURES, "visibilidad")
VIS_TIF = os.path.join(VIS_DIR, "Vis_plataformas_acumulado_sin_pantalla.tif")
LYR_VIS = os.path.join(VIS_DIR, "Vis_plataformas_acumulado_sin_pantalla.lyr")
LYR_GRUPO = os.path.join(VIS_DIR, "05_Analisis_de_visibilidad.lyr")
PLANTILLA = os.path.join(FIXTURES, "documentos", "maplex_ligero.mxd")
OLE = os.path.join(FIXTURES, "documentos", "ole_P09_copia.mxd")

# Lo que cada script necesita. Los .dbf/.shx/.prj van con el .shp: sin ellos ArcMap no lo abre.
_SHP = [VEC[:-4] + ext for ext in (".shp", ".shx", ".dbf", ".prj")]
VIVA = [RASTER, VIS_TIF, LYR_VIS, LYR_GRUPO, PLANTILLA] + _SHP
DISCO = [PLANTILLA, OLE, RASTER] + _SHP


def _sha256(ruta):
    h = hashlib.sha256()
    with open(ruta, "rb") as fh:
        for bloque in iter(lambda: fh.read(1 << 20), b""):
            h.update(bloque)
    return h.hexdigest()


def _todos():
    for carpeta, _, ficheros in os.walk(FIXTURES):
        for f in ficheros:
            ruta = os.path.join(carpeta, f)
            if ruta != REGISTRO:
                yield ruta


def problemas(necesarios):
    """Lista de problemas (vacía si todo está). Mira que existan y, si hay registro, que no
    hayan cambiado los ficheros pedidos."""
    faltan = [r for r in necesarios if not os.path.isfile(r)]
    if faltan:
        return ["falta " + r for r in faltan]
    if not os.path.isfile(REGISTRO):
        return []
    with io.open(REGISTRO, encoding="utf-8") as fh:
        registro = json.load(fh)
    malos = []
    for r in necesarios:
        rel = os.path.relpath(r, FIXTURES)
        apunte = registro.get(rel)
        if apunte and (os.path.getsize(r) != apunte["bytes"] or _sha256(r) != apunte["sha256"]):
            malos.append("cambió " + r)
    return malos


def exigir(necesarios, script):
    """Al arrancar una regresión: si falta algo, se para ANTES de tocar ArcMap. Sin esto, un
    fixture borrado daba cientos de FALLO en cascada (viva) o un FileNotFoundError a mitad
    (disco), con el documento de pruebas ya tocado."""
    malos = problemas(necesarios)
    if malos:
        sys.stdout.write("ABORTA %s: los datos de prueba no están completos (%s)\n" % (script, FIXTURES))
        for m in malos:
            sys.stdout.write("   " + m + "\n")
        sys.stdout.write("Ver tests/fixtures_regresion.py: qué va en cada carpeta.\n")
        sys.exit(2)


def registrar():
    registro = {}
    for ruta in sorted(_todos()):
        registro[os.path.relpath(ruta, FIXTURES)] = {"bytes": os.path.getsize(ruta),
                                                     "sha256": _sha256(ruta)}
    tmp = REGISTRO + ".tmp"
    with io.open(tmp, "w", encoding="utf-8") as fh:
        fh.write(json.dumps(registro, ensure_ascii=False, indent=1, sort_keys=True))
    os.replace(tmp, REGISTRO)
    return registro


if __name__ == "__main__":
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    if "--registrar" in sys.argv:
        print("registrados %d ficheros en %s" % (len(registrar()), REGISTRO))
    else:
        malos = problemas(sorted(set(VIVA + DISCO)))
        print("\n".join(malos) or "fixtures completos en " + FIXTURES)
        sys.exit(1 if malos else 0)
