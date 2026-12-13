# Decisiones de diseño (ADR)

El código y el CHANGELOG citan estas decisiones por su número. Los registros completos son
internos; aquí va lo que hace falta para entender el código: qué se decidió y por qué.

## ADR-004 · arcpy fuera de ArcMap, sobre una copia del documento

`execute_arcpy`, las tres de Data Driven Pages (`list_ddp`, `export_ddp`, `goto_ddp_page`) y
las cinco ambientales (`raster_index`, `hydrology`, `contours`, `topographic_profile`,
`least_cost_path`) necesitan arcpy. Las DDP, en concreto, no existen en ArcObjects .NET.

**Decisión:** el add-in no ejecuta Python dentro de ArcMap. Lanza el Python 2.7 de ArcGIS en
un proceso aparte (`runner.py`, embebido en la DLL) sobre una copia guardada del documento.

**Por qué:** el Python embebido en el proceso de ArcMap era la causa de los cierres del puente
anterior, y un geoproceso pesado congelaba la interfaz. Fuera de proceso, un fallo de arcpy no
tumba ArcMap y la ventana sigue respondiendo. El precio: el código ve la copia, no la sesión
(ver *Semántica de snapshot*, en *Límites conocidos* del README).

## ADR-005 · Sin runner caliente

`execute_arcpy` tarda unos 7 s por llamada, y de ellos unos 6 son `import arcpy`. Un proceso
persistente con arcpy ya importado lo bajaría a casi nada.

**Decisión:** no se hace, de momento.

**Por qué:** el proceso por llamada es justo lo que aísla los fallos. Uno persistente comparte
estado entre llamadas, y un runner huérfano impide cerrar ArcMap: hoy es un caso raro, y con un
runner persistente sería el modo normal.

## ADR-006 · El puente escucha solo en 127.0.0.1

**Decisión:** el add-in escucha solo en el loopback, sin opción para abrirlo a la red. El puerto
sí es configurable (`ARCMAP_BRIDGE_PORT`), como vía de escape cuando un ArcMap zombi lo retiene.
Para un ArcMap en otro equipo, túnel cifrado (SSH o Tailscale).

**Por qué:** el puente no tiene autenticación y `execute_arcpy` ejecuta código arbitrario. El
loopback es la única barrera; abrirlo a la red sería una shell remota. Ver *Seguridad: qué
protege y qué no* en el README.

## ADR-007 · El export que encuentra el mapa dibujando espera fuera de ArcMap

`export_pdf`, `export_jpg`, `export_view_png` y la captura del lienzo fallan con E_PENDING si el
mapa aún se está dibujando.

**Decisión:** el add-in lo intenta una vez y, si el mapa está dibujando, devuelve un error con
el prefijo `dibujando: `. El servidor espera fuera de ArcMap y reintenta cada 3 s, sin mandar
nada al puente entre medias, hasta `ARCMAP_ESPERA_DIBUJO` (120 s).

**Por qué:** la espera estaba dentro del add-in, con `DoEvents` en el hilo de ArcMap, y eso
metía el redibujado pendiente dentro de la llamada del puente. Con etiquetas no terminaba nunca:
ArcMap quedó colgado tres veces. Esperando fuera, ArcMap dibuja en su propio bucle de mensajes.

## ADR-010 · Modo disco: un lote de edición, no un `mxd=` en cada herramienta

El puente solo actúa sobre el documento abierto. Para tocar una serie de planos había que
abrirlos y cerrarlos uno a uno.

**Decisión:** `edit_mxd_lote` aplica una lista de operaciones (las mismas herramientas del
puente) a varios `.mxd` del disco, con ArcMap cerrado o con otro documento abierto. Cada `.mxd`
va en su propio proceso (`arcmap-mcp-disco.exe`), que reutiliza los handlers del add-in sobre el
documento en disco. Guarda, reabre lo guardado y compara antes de dar nada por bueno.

**Por qué:** un lote reutiliza el código probado del puente en vez de duplicarlo, y una sola
entrada con un contrato claro es más segura que un `mxd=` opcional en cada herramienta. Dos
límites se aplican antes de lanzar nada: un `.mxd` con marcos OLE no se toca (guardarlo desde
fuera de ArcMap los corrompe), y tampoco el documento abierto en ArcMap (el siguiente
`save_mxd` pisaría lo hecho).
