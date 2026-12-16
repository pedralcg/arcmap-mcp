# -*- coding: utf-8 -*-
"""generar_fixtures.py  --  Crea desde cero los datos de las regresiones manuales.

    python tests/generar_fixtures.py [carpeta]

Sin carpeta, la de fixtures_regresion.py. Tiene que no existir o estar vacia: este script no
pisa nada. Necesita ArcGIS Desktop con su Python 2.7, Word (el objeto incrustado es un .doc de
tests/fixtures/word97) y que NO haya un ArcMap abierto: abre y cierra el suyo dos veces.
Conviene no tocar el raton mientras dura.

Hace tres cosas: datos, .lyr y documentos sin ArcMap; con ArcMap, el documento con marco OLE y el
guardado final de la plantilla; y registro.json con el SHA-256 de cada fichero. La parte de ArcGIS esta en
generar_fixtures_py27.py. Todo es inventado: ver FILAS alli.

LO QUE NO PUEDE HACER: encender Data Driven Pages, que no esta en ArcObjects ni en arcpy. Deja
ddp\\atlas_sin_activar.mxd listo; para regresion_ddp.py, a mano y una sola vez:
  1. abrirlo en ArcMap y, en la barra Data Driven Pages, «Configuracion de paginas»;
  2. habilitar, con capa «indice» y campo de nombre «PageName»;
  3. guardarlo como ddp\\atlas_ddp.mxd, cerrar ArcMap y `fixtures_regresion.py --registrar`.
"""
import os
import subprocess
import sys

AQUI = os.path.dirname(os.path.abspath(__file__))
if len(sys.argv) > 1:
    os.environ["ARCMAP_REGRESION_FIXTURES"] = os.path.abspath(sys.argv[1])
sys.path[:0] = [AQUI, os.path.join(AQUI, "..", "src")]
import arcmap_mcp_server as s  # noqa: E402
import fixtures_regresion as fx  # noqa: E402


def main():
    raiz = fx.FIXTURES
    if os.path.isdir(raiz) and os.listdir(raiz):
        sys.exit("ABORTA: %s no esta vacia. No se pisa nada: borrala tu o da otra carpeta." % raiz)
    py27 = s._python27_arcgis()
    if not py27:
        sys.exit("ABORTA: no encuentro el Python 2.7 de ArcGIS Desktop.")
    os.makedirs(raiz, exist_ok=True)
    for parte in ("datos", "arcmap"):
        print("--- %s ---" % parte, flush=True)
        r = subprocess.run([py27, os.path.join(AQUI, "generar_fixtures_py27.py"), parte, raiz], timeout=1200)
        if r.returncode:
            sys.exit("ABORTA: la parte '%s' ha fallado; %s queda a medias." % (parte, raiz))
    n, error = s._mxd_marcos_ole(fx.OLE)
    if n != 1:
        sys.exit("ABORTA: el servidor no ve el marco OLE de %s (%s, %s)." % (fx.OLE, n, error))
    streams, error = s._mxd_streams(fx.PLANTILLA, ("Mx Document", "PageLayout"))
    if error or "PageLayout" not in streams or "Mx Document" in streams:
        sys.exit("ABORTA: la plantilla no la ha guardado ArcMap (%s)." % (error or sorted(streams)))
    print("registrados %d ficheros" % len(fx.registrar()))
    malos = fx.problemas(sorted(set(fx.VIVA + fx.DISCO)))
    print("\n".join(malos) or "fixtures completos en " + raiz)
    sys.exit(1 if malos else 0)


if __name__ == "__main__":
    main()
