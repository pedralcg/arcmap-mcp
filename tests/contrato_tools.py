# -*- coding: utf-8 -*-
"""
contrato_tools.py  ──  Qué manda cada tool al puente, llamada con lo mínimo.

Lo usa `test_client_protocol.TestContratoConElPuente`: llama a cada tool por MCP
(`mcp.call_tool`, igual que un cliente) con un cliente espía en lugar del puente y
compara el comando y los parámetros que salen con `fixtures/contrato_tools_puente.json`.

Por qué existe: la regresión en vivo habla con el socket por su cuenta y no ejecuta el
Python de las tools. Un valor por defecto cambiado en una firma (`dpi`, `resolver_capas`),
un parámetro que la tool deja de reenviar (`where`) o un nombre mal escrito no los veía
ningún test (mutaciones S3, S4 y S7 de la revisión del 2026-12-09).

Si cambias A PROPÓSITO lo que manda una tool, regenera el contrato y revisa el diff:

    python tests/contrato_tools.py

El diff del JSON es el cambio de contrato con el add-in: tiene que poder explicarse.
"""
import asyncio
import base64
import io
import json
import os
import sys

AQUI = os.path.dirname(os.path.abspath(__file__))
FIXTURE = os.path.join(AQUI, "fixtures", "contrato_tools_puente.json")
sys.path.insert(0, os.path.join(AQUI, "..", "src"))

import arcmap_mcp_server as servidor  # noqa: E402

# Tools que no hablan con el puente: leen ficheros o lanzan procesos aparte. Tienen sus
# propios tests (auditor, lote, OLE).
LOCALES = {"get_ole_tables", "describe_mxd", "audit_folder", "export_mxd_lote",
           "edit_mxd_lote", "compare_mxd"}

# Valor de ejemplo para cada argumento obligatorio que no se arregla con su tipo.
ESPECIAL = {
    "ruta": r"C:\t\a.mxd", "salida": r"C:\t\o.pdf", "code": "result = 1",
    "cambios_sin_guardar": "descartar", "workspace": r"C:\t", "fuente": r"C:\t\a.shp",
    "lyr_file": r"C:\t\a.lyr", "origen": r"C:\t\b.mxd", "tool": "analysis.Buffer",
    "escala": 5000, "cambios": {"a": "b"}, "indice": "NDVI", "bandas": {"rojo": 1, "nir": 2},
    "operacion": "fill", "parametros": {"mdt": r"C:\t\m.tif", "salida": r"C:\t\f.tif"},
    "mdt": r"C:\t\m.tif", "intervalo": 10, "superficie": r"C:\t\m.tif", "lineas": r"C:\t\l.shp",
    "coste": r"C:\t\c.tif", "destino": r"C:\t\d.shp", "entrada": r"C:\t\e.shp",
    "propiedades": {"AREA": "SUP"}, "ruta_antigua": r"C:\v", "ruta_nueva": r"C:\n",
    "visible": True,
}
POR_TIPO = {"string": "X", "integer": 7, "number": 1.5, "boolean": True,
            "array": ["a"], "object": {"k": "v"}}


class Espia(object):
    """Apunta cada envío y responde ok, con una imagen por si la tool la espera."""

    def __init__(self):
        self.llamadas = []

    def send(self, ctype, params=None, timeout=None):
        self.llamadas.append({"comando": ctype, "params": params or {}})
        return {"ok": True, "result": {"imagen_b64": base64.b64encode(b"x").decode()}}


def _ejemplo(nombre, esquema):
    if nombre in ESPECIAL:
        return ESPECIAL[nombre]
    tipo = esquema.get("type") or (esquema.get("anyOf") or [{}])[0].get("type", "string")
    return POR_TIPO.get(tipo, "X")


async def _medir():
    contrato = {}
    for t in await servidor.mcp.list_tools():
        if t.name in LOCALES:
            continue
        props = t.inputSchema.get("properties", {})
        args = {k: _ejemplo(k, props[k]) for k in t.inputSchema.get("required", [])}
        espia = Espia()
        original = servidor._client
        servidor._client = espia
        try:
            await servidor.mcp.call_tool(t.name, args)
        finally:
            servidor._client = original
        contrato[t.name] = {"args": args, "envios": espia.llamadas}
    return contrato


def medir():
    """Contrato actual: {tool: {"args": ..., "envios": [{"comando", "params"}]}}."""
    # Normaliza por JSON: tuplas y listas tienen que compararse igual que en el fixture.
    return json.loads(json.dumps(asyncio.run(_medir()), ensure_ascii=False))


def leer_fixture():
    with io.open(FIXTURE, encoding="utf-8") as fh:
        return json.load(fh)


if __name__ == "__main__":
    texto = json.dumps(medir(), ensure_ascii=False, indent=1, sort_keys=True) + "\n"
    tmp = FIXTURE + ".tmp"
    with io.open(tmp, "w", encoding="utf-8", newline="\n") as fh:
        fh.write(texto)
    os.replace(tmp, FIXTURE)
    print("contrato regenerado:", FIXTURE)
