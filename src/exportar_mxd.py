# -*- coding: utf-8 -*-
"""
exportar_mxd.py  --  Exporta el layout de UN .mxd a JPG o PDF, en su propio proceso.

Lo lanza la herramienta `export_mxd_lote` del servidor, con el Python 2.7 de ArcGIS,
UN proceso por documento. Ese aislamiento es la razón de existir de este fichero:

- Un proceso arcpy que ya ha exportado un layout NO vuelve a exportar otro. Medido
  el 2026-09-22 sobre planos de 94-141 capas: en un mismo proceso salió el PRIMER
  export y fallaron los cuatro siguientes con "PageLayoutObject: error durante
  ejecución de ExportToJPEG", aunque el proceso no hubiera guardado nada. Un proceso
  nuevo por documento: 7 de 7, y luego tandas de 14 sin un fallo.
- Exportar así funciona CON ArcMap abierto (comprobado ese mismo día), a diferencia
  de lo que se creía por la contención de licencia.

Uso:
    python27 exportar_mxd.py <trabajo.json>
    trabajo = {"mxd": ruta, "salida": ruta, "formato": "jpg"|"pdf", "dpi": int,
               "si_capas_rotas": "exportar"|"fallar"}

El trabajo va en un JSON UTF-8 y no en argumentos a propósito: en Python 2 sobre
Windows `sys.argv` llega en bytes de la codepage ANSI, y una tilde en la ruta es
justo el caso normal en este trabajo (ver `ruta_unicode` en auditor_mxd.py).

Salida: una sola línea JSON ASCII por stdout. Nunca lanza: los fallos van dentro.
El export se hace a un TEMPORAL junto al destino y solo al final se mueve encima,
así que un fallo a mitad no se lleva por delante el plano que ya había.
"""
import io
import json
import os
import sys
import time
import traceback
import uuid


def _responder(datos):
    sys.stdout.write(json.dumps(datos, ensure_ascii=True))
    sys.stdout.flush()


def _texto(ex):
    try:
        return unicode(ex)  # noqa: F821 (Python 2)
    except Exception:
        return repr(ex)


# Sustituir el plano: reintentos con espera creciente (0,5 + 1 + 2 + 4 + 4 s). Lo que
# retiene el temporal recién escrito suele ser un cliente de sincronización o un antivirus
# que lo suelta en segundos. Módulo, no constantes locales, para que las pruebas los bajen.
_REINTENTOS_MOVER = 6
_ESPERA_MOVER = 0.5


def _sustituir(origen, destino):
    """Pone `origen` en el sitio de `destino` en UN paso (MoveFileExW con
    REPLACE_EXISTING): si falla, el plano anterior sigue intacto.

    Antes se hacía `os.remove(destino)` + `os.rename(origen, destino)`. Si el rename fallaba
    (Dropbox o el antivirus con el temporal cogido), el plano viejo ya estaba borrado y el
    nuevo se quedaba con nombre aleatorio sin que la respuesta lo dijera (N-05, revisión
    2026-12-09). Python 2.7 no tiene `os.replace`.
    """
    import ctypes
    from ctypes import wintypes
    kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)
    mover = kernel32.MoveFileExW
    mover.argtypes = [wintypes.LPCWSTR, wintypes.LPCWSTR, wintypes.DWORD]
    mover.restype = wintypes.BOOL
    reemplazar_y_escribir = 0x1 | 0x8   # MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH
    espera = _ESPERA_MOVER
    error = 0
    for intento in range(_REINTENTOS_MOVER):
        if mover(origen, destino, reemplazar_y_escribir):
            return intento
        error = ctypes.get_last_error()
        if intento < _REINTENTOS_MOVER - 1:
            time.sleep(espera)
            espera = min(espera * 2, 4.0)
    mensaje = ctypes.FormatError(error)
    if isinstance(mensaje, str):
        mensaje = mensaje.decode("mbcs", "replace")
    raise OSError(error, mensaje.strip())


def main():
    inicio = time.time()
    try:
        with io.open(sys.argv[1], "r", encoding="utf-8") as f:
            trabajo = json.loads(f.read())
        ruta = trabajo["mxd"]
        salida = trabajo["salida"]
        formato = trabajo.get("formato", "jpg").lower()
        dpi = int(trabajo.get("dpi", 230))
        si_rotas = trabajo.get("si_capas_rotas", "exportar")
    except Exception as ex:
        _responder({"ok": False, "fase": "leer trabajo", "error": _texto(ex)})
        return 1

    base, ext = os.path.splitext(salida)
    tmp = u"%s.mcp-%s%s" % (base, uuid.uuid4().hex[:8], ext)
    fase = u"importando arcpy"
    rotas = None
    try:
        import arcpy.mapping as MAP
        fase = u"abriendo documento"
        mxd = MAP.MapDocument(ruta)
        fase = u"comprobando capas"
        rotas = _capas_rotas(MAP, mxd)
        if si_rotas == "fallar" and rotas.get("capas_rotas"):
            # Antes de exportar nada: el plano que ya había se queda como estaba.
            del mxd
            datos = {"ok": False, "fase": fase,
                     "error": u"no se exporta: %d capa(s) rota(s) salen en el plano y "
                              u"si_capas_rotas='fallar'" % len(rotas["capas_rotas"]),
                     "segundos": round(time.time() - inicio, 1)}
            datos.update(rotas)
            _responder(datos)
            return 1
        fase = u"exportando"
        if formato == "pdf":
            MAP.ExportToPDF(mxd, tmp, resolution=dpi)
        else:
            MAP.ExportToJPEG(mxd, tmp, resolution=dpi)
        del mxd
        fase = u"moviendo al destino"
        if not os.path.isfile(tmp) or os.path.getsize(tmp) == 0:
            raise RuntimeError(u"arcpy no dio error pero no escribió nada")
        sobrescrito = os.path.exists(salida)
        reintentos = _sustituir(tmp, salida)
    except Exception as ex:
        datos = {"ok": False, "fase": fase, "error": _texto(ex),
                 "traceback": traceback.format_exc().decode("mbcs", "replace"),
                 "segundos": round(time.time() - inicio, 1)}
        if fase == u"moviendo al destino" and os.path.isfile(tmp) and os.path.getsize(tmp) > 0:
            # El plano nuevo está hecho y el anterior sigue en su sitio: se conserva el nuevo
            # y se dice dónde, en vez de borrarlo y perder el export.
            datos["plano_nuevo_en"] = tmp
            datos["error"] = (u"el plano se exportó pero no se pudo poner en su sitio (%s); el "
                              u"anterior sigue intacto en «%s» y el nuevo está en «%s». Cierra lo "
                              u"que lo tenga abierto (sincronización, visor, antivirus) y "
                              u"renómbralo, o vuelve a exportar." % (datos["error"], salida, tmp))
        else:
            try:
                if os.path.exists(tmp):
                    os.remove(tmp)
            except Exception:
                pass
        datos.update(rotas or {})
        _responder(datos)
        return 1

    datos = {"ok": True, "salida": salida, "bytes": os.path.getsize(salida),
             "sobrescrito": sobrescrito, "segundos": round(time.time() - inicio, 1)}
    if reintentos:
        datos["reintentos_al_mover"] = reintentos
    datos.update(rotas or {})
    _responder(datos)
    return 0


def _capas_rotas(mapping, mxd):
    """Las capas rotas que SALEN en el plano, con el criterio de audit_folder (capa,
    grupos y marco en la hoja). Visto el 2026-10-06: cuatro planos exportados con «ok»
    y sin cantones, porque alguien había movido la capa minutos antes. Nunca lanza: si
    no se puede averiguar, se dice y el export sigue, que es lo que hacía antes."""
    try:
        import auditor_mxd
        capas, _marcos, _pagina = auditor_mxd.capas_y_marcos(mapping, mxd)
        salen, sin_decidir = auditor_mxd.rotas_en_plano(capas)
        datos = {"capas_rotas": salen}
        if sin_decidir:
            datos["capas_rotas_sin_decidir"] = sin_decidir
        return datos
    except Exception as ex:
        return {"capas_rotas_error": _texto(ex)}


if __name__ == "__main__":
    sys.exit(main())
