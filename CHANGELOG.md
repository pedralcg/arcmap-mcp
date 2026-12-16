# Changelog — arcmap-mcp

Formato inspirado en [Keep a Changelog](https://keepachangelog.com/es/); versionado
[SemVer](https://semver.org/lang/es/).

## [Sin publicar]

### Pruebas

- **Los datos de las regresiones manuales se crean con un script** (`tests/generar_fixtures.py`).
  Antes dependían de copias de planos reales que solo existían en un equipo. Ahora todo es
  inventado: datos, `.lyr`, un documento con Maplex, leyenda, dos marcos y rutas relativas, y otro
  con un marco OLE de verdad. Las regresiones en vivo y de disco pasan con ellos. El atlas de Data
  Driven Pages queda preparado, pero hay que activarlo a mano en ArcMap.
- La regresión en vivo ya no depende de haber pasado antes la de disco, y
  `fixtures_regresion.py --registrar` ya no falla con ArcMap abierto por los `.lock`.

## [2.20.1] - 2026-12-14

Dos arreglos que la revisión de la 2.20.0 dejó como «plausibles» y que se han reproducido en
vivo. Sin herramientas nuevas: 80, como en la 2.20.0.

### Corregido

- **`run_geoprocessing(fuera_de_arcmap=True)` con una capa con tabla unida.** La capa se pasaba
  por la ruta de su fuente, que no lleva la unión: el geoproceso salía sin los campos unidos y
  respondía `ok`. Ahora da error, como ya pasaba con una definition query o una selección, y
  propone lanzarlo dentro de ArcMap o exportar antes la capa con la unión.
- **Comandos en mitad de un dibujado tras cambiar de vista.** El add-in no ejecuta un comando
  mientras ArcMap dibuja, pero solo vigilaba la pantalla de la vista activa: al pasar de datos a
  composición (o al revés) la vista nueva se vigilaba tarde y el primer comando podía correr en
  pleno dibujado (medido: a 0,4 s de un dibujado de 9 s). Ahora se vigilan desde el principio
  la composición y todos los data frames del documento.

## [2.20.0] - 2026-12-13

Una versión de arreglos, sin herramientas nuevas: sale de una revisión completa del código
(núcleo, handlers, contrato, seguridad, publicación y pruebas). Lo más visible: los valores
únicos sobre campos decimales ya se dibujan, y varias herramientas que respondían «ok» sin
haber hecho lo pedido, o que dejaban el plano a medias al fallar, ya no lo hacen. El README
estrena una sección de seguridad. 80 herramientas, como en la 2.19.0.

### Corregido

- **Valores únicos sobre campos decimales.** `set_unique_values_symbology` y
  `edit_symbol(anadir_valores=...)` comparaban los valores como texto con otro formato que
  ArcMap, y en un campo `Double` todas las entidades caían en «el resto» (gris) con la
  respuesta en verde. Ahora los valores se escriben como los escribe ArcMap, y la respuesta
  trae `dibujo`: cuántas entidades se dibujan con su clase, leído entidad a entidad.
- **Bordes con estilo nulo.** `edit_symbol` leía y cambiaba el color de un borde que no se
  dibuja (estilo nulo con un color «muerto»): la lectura decía negro y el cambio no se veía.
- **Lo que falla ya no deja el plano a medias.** `edit_symbol`, `set_frame_clip` y
  `set_legend` restauran lo que habían tocado si fallan a mitad (el encabezado, el recorte, la
  fuente de la leyenda).
- **Encuadres y lecturas con definition query o selección.** `zoom_to_layer` y `set_extent`
  encuadran lo que deja pasar la definition query; `get_layer_info.num_features` es el total de
  la capa (antes, sin decirlo, las seleccionadas) y las lecturas avisan cuando solo leen la
  selección.
- **`set_labels(por_valor=...)` sobre un campo de una tabla unida.**
- **`replace_data_source`** comprueba también los campos de una definition query sin comillas.
- **`replace_text`**: un cambio solo de mayúsculas (`{"KM": "km"}`) daba 0 cambios; ahora se
  aplica. Al renombrar capas refresca las leyendas, como `rename_layer`, y un nombre que dejaría
  la capa inalcanzable (`/`, `\`, `#`, `visible:`) se omite y se dice.
- **`set_raster_symbology`**: `colores` o `etiquetas` mal formados eran error silencioso (rampa
  por defecto); ahora son error. En modo `unico` la respuesta se lee del renderer y avisa de los
  valores que no están en el ráster; con `cortes`, avisa si el máximo pasa del último.
- **Homónimos**: `set_active_df` y los marcadores elegían el primero en silencio; ahora es error.
- **`get_layer_info` de un ráster** da el CRS y la extensión nativos, no los del data frame.
- **Runner arcpy**: un error de Windows con tilde perdía la salida; las rutas con tilde escritas
  sin `u""` en `execute_arcpy` se avisan. La salida de error del proceso se espera de verdad
  (la espera anterior volvía al instante).
- **`export_mxd_lote`** ya no borra el plano anterior antes de tener el nuevo: si el cambio
  falla, quedan los dos y se dice dónde.
- **Lotes**: `edit_mxd_lote` rechaza claves desconocidas en las operaciones y no toca un `.mxd`
  abierto en cualquier ArcMap; verifica `copy_layout_elements` y lo aplicado en otro data frame;
  no pisa un `.bak` anterior; un `.mxd` cuyos marcos OLE no se pueden contar no se toca.
- **`ping` responde mientras otra herramienta trabaja**: el servidor ya no se bloquea.
- Una conexión cortada a mitad de respuesta es `puente_caido`, no un error crudo.

### Cambiado

- **`export_ddp`** valida sus parámetros antes de abrir el documento y **no sobrescribe** un PDF
  sin `sobrescribir=True`, como los demás exports. Avisa de que lee el `.mxd` guardado. Exige
  el add-in 2.20.0.
- **Timeouts**: las variables `ARCMAP_*_TIMEOUT` las lee también el add-in, y el servidor espera
  un margen más, así que vence primero el add-in con un error que dice qué pasó. El corto pasa
  de 60 a 65 s en el servidor.
- **Rutas de salida**: «`C:plano.pdf`» y «`\plano.pdf`» ya no pasan por absolutas.
- `set_extent` con `coords` y `capa` a la vez, y `get_canvas_screenshot` con un `modo`
  desconocido, son error. `edit_mxd_lote` y `compare_mxd` validan `timeout_por_documento`.
- `goto_ddp_page`, `set_workspace`, `get_workspace` y `ping` describen lo que hacen de verdad.

### Seguridad

- **Sección nueva en el README, «Seguridad: qué protege y qué no»**: qué herramientas ejecutan
  código, quién puede hablar con el puente y qué hacer con documentos de terceros.
- El instalador deja la carpeta de instalación y `C:\MCP_Logs` escribibles solo por tu cuenta,
  los administradores y SYSTEM.
- CI con las acciones fijadas por SHA y el token en solo lectura.

### Instalación

- El instalador usa la carpeta **Documentos real** (redirigida a OneDrive o por directiva), elige
  el Python 2.7 con el mismo criterio que el add-in, retira los ficheros que la versión nueva ya
  no trae y admite varios clientes desde `INSTALAR.bat` (`-Clientes claude-code,gemini`).
- `mcp>=1.30.0` y `--upgrade` al instalar: las dependencias se actualizan.
- `-Desinstalar` borra los ejecutables del modo disco, y el servidor poda los de versiones
  anteriores.
- `start-arcmap-mcp.ps1` exige Python 3.10 o más y no confunde el atajo de la Microsoft Store.
- `THIRD-PARTY-NOTICES.md` con la licencia de Newtonsoft.Json, también dentro del `.esriaddin`.
- El modo disco solo escribe en stderr los ensamblados de ESRI que no resuelve (detalle de
  @psf412 en el [PR #15](https://github.com/pedralcg/arcmap-mcp/pull/15)).

### Pruebas

- Contrato de cada herramienta con el puente (`tests/contrato_tools.py`): las 74 que hablan con
  el add-in, llamadas como un cliente MCP, contra un contrato fijo. De 12 mutaciones del código,
  antes sobrevivían 9; ahora mueren las 12.
- CI en Windows además de Linux (Python 3.10 y 3.12), con el parseo de los `.ps1` y la
  comprobación de que las versiones cuadran.
- Las regresiones manuales leen sus datos de una carpeta fuera de `C:\temp`, se paran si falta
  alguno y cuentan los bloques que se saltan.
- Con el `.esriaddin` de esta versión instalado en ArcMap 10.5: `regresion_sesion_viva.py`
  **585/0** sin bloques saltados y `regresion_disco.py` **50/0**. Sin ArcMap: 241 tests y 71
  casos del runner en Python 2.7. `regresion_ddp.py` no se ha pasado en esta versión: necesita
  un documento con atlas.

## [2.19.0] - 2026-11-30

El modo disco (`edit_mxd_lote`) vuelve a funcionar en ArcMap 10.6–10.8 con el paquete publicado,
que se compila en 10.5. Es el arreglo de @psf412 en el
[PR #15](https://github.com/pedralcg/arcmap-mcp/pull/15), probado en su 10.8 y en 10.5. Además,
dos herramientas nuevas para calcar un plano fuera de ArcMap (`describe_layout` y
`extract_picture`), `data_frame` en las lecturas de capa para leer el localizador sin activarlo,
compilación contra la versión de ArcGIS que haya instalada y el README en chino simplificado.
80 herramientas (78 + 2).

### Añadido

- **`describe_layout`**: la composición de la sesión viva con medidas y estilo, para calcar un plano
  en otra herramienta sin medir sobre una imagen exportada. Por elemento, su caja en unidades de
  página (los textos, medidos dibujados); de los textos, fuente, tamaño, negrita, color, alineación
  y halo; de los gráficos, forma, vértices, relleno y trazo; de los data frames, escala, extensión,
  CRS, borde, fondo y cuadrículas (intervalo, estilo de líneas o cruces, etiquetas); y las entradas
  de la leyenda, el marcador del norte, la escala y las imágenes. Hasta ahora, posiciones y tamaños
  salían con arcpy sobre la copia en disco, y colores de borde, negrita y cuadrícula, a ojo sobre un
  PNG. Un elemento sin posición válida en la página se marca `sin_posicion` en vez de dar una caja
  inventada.
- **`extract_picture`**: guarda a PNG la imagen de un elemento de imagen del layout, a su tamaño en
  píxeles, sobre todo la **incrustada**, que no tiene fichero (el logo del cajetín) o cuyo origen ya
  no existe (una firma que apuntaba al escritorio de otro equipo). Hasta ahora había que recortarla
  de un export a 300 ppp. Se elige por `nombre`, por `region` de página o por `indice`, también
  dentro de grupos; si casan varias, no elige. El PNG se escribe a un temporal y se reabre antes de
  dejarlo en su sitio. Una imagen incrustada sale **sin transparencia**: ArcMap la guarda como BMP
  de 24 bits, y el mapa de bits que se extrae coincide con ese BMP píxel a píxel (medido sobre un
  plano real). Las imágenes vectoriales (EMF) se rechazan.
- **`data_frame`** opcional en `list_layers`, `get_layer_info`, `save_layer_as_lyr` y
  `apply_symbology_from_layer`: leen o tocan otro marco por su nombre **sin activarlo**. Para el
  localizador de un plano, que tiene sus propias capas y otra simbología, había que hacer
  `set_active_df` de ida y vuelta, y si la llamada fallaba a medias el usuario se quedaba con el
  marco cambiado. Con un add-in anterior, el servidor rechaza el parámetro en vez de dejar que lea
  el marco activo como si fuera el pedido.
- **README en chino simplificado** (`README.zh-CN.md`), traducción de la v2.18.0 por @psf412
  ([PR #12](https://github.com/pedralcg/arcmap-mcp/pull/12)). Si difiere del README en español,
  manda el español.

### Cambiado

- **`build.ps1 -ArcGISVersion 10.x`** compila el add-in y el modo disco contra la versión de
  ArcGIS instalada sin editar los `.csproj`; por defecto sigue siendo 10.5. De @psf412
  ([PR #14](https://github.com/pedralcg/arcmap-mcp/pull/14)).

### Corregido

- **El modo disco no arrancaba en ArcMap 10.6–10.8** con el `.esriaddin` publicado: el ejecutable
  pide `ESRI.ArcGIS.System, Version=10.5.0.0`, y el `.exe.config` del paquete solo lleva las
  redirecciones de la máquina que compiló (`9.3–10.4 → 10.5`), así que en un 10.8 fallaba con
  `FileNotFoundException` antes de abrir ningún .mxd. Ahora, cuando el binding normal falla, un
  `AssemblyResolve` carga el ensamblado ESRI de la versión instalada (la carpeta `bin` del
  Desktop que indique el registro y, si no, la GAC), y solo si lleva la firma de ESRI
  (`PublicKeyToken` comprobado). Vale también para el `.esriaddin` instalado a mano, sin pasar por
  el instalador. El log apunta el `.exe` y el `.config` que se usan de verdad. Informe, arreglo y
  prueba en 10.8 de @psf412 ([PR #15](https://github.com/pedralcg/arcmap-mcp/pull/15)); en 10.5,
  `regresion_disco.py` 50/0.

## [2.18.0] - 2026-11-05

`run_geoprocessing` ya puede llamar a modelos y scripts de un toolbox propio (`.tbx` o `.pyt`) por
su ruta, y acepta el prefijo `arcpy.` que se copia de cualquier script. Es la aportación de
@psf412 en el [PR #10](https://github.com/pedralcg/arcmap-mcp/pull/10), terminada y probada en vivo
sobre ArcMap 10.5. Además: avisos en `set_extent` cuando ArcMap estira la extensión a la proporción
del marco (el caso del [issue #8](https://github.com/pedralcg/arcmap-mcp/issues/8)), y en
`count_features` cuando cuenta sobre la selección; la simbología graduada respeta la definition
query, y `CalculateValue` avisa de que ejecuta Python sin guardas. Sin herramientas nuevas (78).

### Cambiado

- **`set_extent`** devuelve también `extent_pedida` y un `aviso` cuando ArcMap estira un eje más
  de un 1 % para ajustar la extensión a la proporción del marco de datos (el caso del
  [issue #8](https://github.com/pedralcg/arcmap-mcp/issues/8): 724686 de ancho pedidos, 1449372
  obtenidos). Antes la respuesta ya daba la extensión real, pero había que compararla a mano.
  Vale igual en vivo y en `edit_mxd_lote`, cuya verificación ya aceptaba ese ajuste.
- **`count_features`** dice si contó sobre la selección (`sobre_seleccion`, `seleccionadas`).
  Con entidades seleccionadas siempre contó dentro de ellas, pero la documentación decía
  «sin `where`, el total de la capa»: 1 de 137 se leía como el total.
- **`run_geoprocessing`** con `management.CalculateValue` avisa en la respuesta: evalúa Python
  arbitrario dentro de ArcMap, sin las guardas de `execute_arcpy`, y si el código cae se lleva
  ArcMap con lo no guardado. Sigue funcionando; el riesgo queda documentado.

### Corregido

- **`set_graduated_symbology`** clasificaba con todos los valores de la tabla aunque la capa
  tuviera definition query: con una query que dejaba 11 de 24 entidades, los cortes iban hasta
  el máximo de la capa, que no se dibujaba, y tres de cuatro clases quedaban vacías. Ahora el
  histograma sale de lo que pasa la definition query, como en ArcMap. El docstring, además, se
  contradecía (recomendaba una definition query que luego ignoraba).
- **`set_extent`** devolvía error cuando ArcMap seguía dibujando al leer la escala (`E_PENDING`,
  0x8000000A), aunque la extensión ya estuviera aplicada. Ahora responde con `escala: null` y
  un aviso.
- **`get_canvas_screenshot`** pedida en la vista que no está activa captura la activa, y el
  add-in lo avisaba, pero el servidor devolvía solo la imagen: un «layout» que era la vista de
  datos pasaba por bueno. Ahora el aviso llega como texto junto a la imagen.
- **`run_geoprocessing` no podía llamar a un `.tbx` propio** (herramientas de modelo o de script):
  `NombreGp` partía el nombre por el **primer** punto y tomaba por alias de toolbox cualquier cosa
  que hubiera delante, así que una ruta como `C:\…\ArcGIS10.8\…\mis.tbx\MiModelo` se convertía en
  `8\…\MiModelo_C:\workspace\ArcGIS10` y el geoprocesador respondía «No existe la herramienta».
  Y pasarla tal cual tampoco basta: `IGeoProcessor.Execute` **no ejecuta por ruta** (E_FAIL sin
  arrancar, medido en 10.5 dentro y fuera de ArcMap). Ahora un nombre con `\`, `/` o `:` se toma
  por `toolbox.tbx|.pyt\[toolset\]Herramienta`: se añade el toolbox y se llama a
  `Herramienta_alias`, con la firma comprobada como en las del sistema. Se rechaza **antes de
  añadirlo** un toolbox cuyo alias ya use otro (una copia con alias `management` dejaba
  `management.GetCount` en «not unique» para toda la sesión) y uno sin alias cuyo nombre ya exista.
  Lo que no es ruta se trata como antes (siguen valiendo `3d.Slope` y el alias de un toolbox propio
  importado). Solo dentro de ArcMap: con `fuera_de_arcmap=True` una ruta da error claro. La
  respuesta avisa de que un script tool o un `.pyt` es código Python que corre en ArcMap.
  Reproducido el 2026-11-04 (ArcMap 10.8): la misma llamada devolvía
  `nombre GP '8\Desktop10.8\…\GetCount_C:\workspace\ArcGIS10'`.
  Gracias a @psf412 por el informe y el arreglo ([PR #10](https://github.com/pedralcg/arcmap-mcp/pull/10)).
- **`run_geoprocessing` rechazaba el prefijo `arcpy.`** que se copia de cualquier script
  (`arcpy.management.GetCount` → `management.GetCount_arcpy`, «No existe»). Ahora se acepta y se
  ignora, como hace arcpy, en las dos vías. El aviso de `CalculateValue` también reconoce esa
  forma: sin ello, `arcpy.management.CalculateValue` habría corrido sin aviso.

## [2.17.0] - 2026-10-28

La versión de las series de planos. `edit_mxd_lote` edita varios .mxd del disco sin abrirlos en
ArcMap, con los mismos handlers del add-in, y crea planos desde una plantilla con variaciones por
hoja. Llegan doce herramientas nuevas (78), entre ellas `replace_data_source`, `replace_text`,
`compare_mxd`, `open_mxd` y `set_legend`, y mucho más control sobre leyendas, etiquetas Maplex,
símbolos y textos del layout. Se corrigen los dos fallos del
[issue #8](https://github.com/pedralcg/arcmap-mcp/issues/8) (gracias a @HeyElowen por el informe
y por reproducirlo con control de variables) y los de una revisión completa previa a publicar.

Verificado en sesión viva: **480/0** en `regresion_sesion_viva.py`, **50/0** en
`regresion_disco.py` (modo disco, leyendo lo guardado desde otro proceso) y `regresion_ddp.py`
**14/0**; **199 tests** sin ArcMap. Cada bloque nuevo lleva control: con la 2.16.0 falla en los
mismos puntos. Probada además desde el cliente MCP sobre copias de planos reales, mirando el plano
exportado.

### Añadido

**Modo disco (ADR-010)**
- **`edit_mxd_lote`** (nueva): aplica una lista de operaciones (las herramientas vivas con sus
  parámetros: leyendas, etiquetas, simbología, textos, TOC, `set_frame_clip`...) a varios .mxd y
  los guarda sin abrirlos en ArcMap. Lo ejecuta `arcmap-mcp-disco.exe`, que viaja dentro del
  `.esriaddin` y usa los mismos handlers del add-in. Todo o nada por documento, `.bak` previo, y
  verificado reabriendo: las mismas lecturas antes de guardar y al reabrir. Se niega a tocar los
  .mxd con marcos OLE y el documento abierto en ArcMap. `en_paralelo` (1-4) lanza varios
  documentos a la vez; en planos pesados es lo que lo hace rentable frente a la vía en vivo.
- **Variaciones por plano**: `variables_por_mxd` (un `{MUP}` en cualquier texto de las
  operaciones toma el valor de cada plano) y `operaciones_por_mxd` (propias de cada plano, detrás
  de las comunes). Todo se valida antes de lanzar nada.
- **Planos desde una plantilla** (`plantilla` o `plantilla_por_mxd`, `sobrescribir`): abre la
  plantilla, aplica las operaciones y guarda con «Guardar como», que reescribe las rutas
  relativas. Una copia a mano del mismo plano rompe capas; la del lote no.
- **`set_extent` y `set_scale` en el lote**, comprobadas al reabrir.
- **Verificación honesta**: compara también la fuente de cada capa, y una lectura que falla (antes
  y después, igual) deja el documento guardado pero **no verificado**
  (`verificacion.lecturas_fallidas`), en vez de darlo por bueno. La respuesta va resumida y lo
  completo se escribe en un JSON (`detalle_completo`; `detalle=True` lo devuelve también).
- **`compare_mxd`** (nueva, sin puente): compara un plano con su plantilla u otra hoja de la serie
  (capas, simbología clase a clase, etiquetado, textos del layout y leyendas con su formato) y da
  cada diferencia como `[plano, referencia]`. Lee los dos con `arcmap-mcp-disco.exe` en modo solo
  lectura.

**Herramientas nuevas**
- **`replace_data_source`**: apunta una capa a otro dataset conservando simbología, etiquetas y
  definition query; en un ráster clasificado restaura cortes, etiquetas, colores y encabezado.
  Antes de reapuntar comprueba la geometría (deducida del símbolo si la capa está rota) y los
  campos del renderer: si no casan, es error. También en el lote.
- **`replace_text`**: buscar y reemplazar por diccionario en textos, nombres de capa, etiquetas de
  clase y encabezados, por palabra completa; `simular`. `conservar_mayusculas` adapta la mayúscula
  inicial del original sin bajar las siglas ni los nombres propios que traiga el reemplazo.
- **`set_legend`**: lo que es de la leyenda entera. `tamano` fija la letra de todas las entradas y
  apaga el «ajuste automático» de 10.1+, que encogía la letra al dibujar; `recuadro` ajusta el
  marco al tamaño natural y dice si cabe; `columnas`; y formato: `fuente`, `negrita_nombres`,
  `negrita_etiquetas`, `parche` y `separaciones`. Con varias leyendas, `indice` (sin él se elige la
  del data frame activo; si no hay una sola, el error las lista).
- **`rename_layer`**: cambia el nombre de una capa o grupo en la TOC y la leyenda sin sustituirla;
  la entrada conserva su posición y sus opciones.
- **`duplicate_layer`**: copia una capa con simbología, etiquetas y definition query propias.
- **`set_frame_clip`**: recorta un data frame a la forma de una capa de polígonos, con capas
  excluidas, o quita el recorte.
- **`save_layer_as_lyr`**: guarda una capa o un grupo como `.lyr`, escrito a un temporal y reabierto
  antes de dejarlo en su sitio. También en el lote.
- **`copy_layout_elements`**: copia elementos del layout de otro .mxd (los logos del cajetín),
  también desde dentro de grupos, por `nombres` o `region`, en la misma posición; `quitar` borra
  antes los viejos. Una imagen incrustada viaja con sus bytes. También en el lote.
- **`open_mxd`**: abre otro .mxd en la misma sesión sin cerrar ArcMap (3-6 s frente a ~45 s de
  relanzarlo). `cambios_sin_guardar` (`guardar` | `descartar`) es obligatorio, porque ArcMap
  pregunta con un diálogo que dejaría el puente colgado. Se niega con una sesión de edición abierta
  y con el documento que ya está abierto.
- **`get_ole_tables`**: lee las tablas de los objetos incrustados de un .mxd (Word 97-2003 y 2007+)
  desde el fichero, sin ArcMap ni Word, y solo las de los objetos que usan los marcos del layout.
  Solo lectura: editarlas desde el puente bloquearía ArcMap.

**Parámetros nuevos**
- **`set_labels`**: `where` (filtro SQL de la clase, comprobado contra la tabla con sus uniones),
  `fuente`, `negrita`, `cursiva`; en Maplex, `nunca_quitar`, `sobrepasar_entidad`, `buffer`,
  `colocacion_linea`, `parte_mayor` (rotular solo la parte mayor de un multiparte),
  `sin_duplicados_m`, `tamano_minimo_m` y `repetir_cada_mm`. `copiar_de` clona las clases de
  otra capa.
- **`set_labels(por_valor={"campo": ...})`**: una clase de etiquetas por valor, cada una del color
  de su categoría (o de `colores`), con un tono oscuro si viene de un relleno para que se lea. Con
  `where`, el filtro se compone con AND en cada clase. Con `color` es error: el color de cada valor
  va en `por_valor.colores`.
- **`set_text_element`**: `x`, `y` y `tamano` con `antes`/`ahora` leídos; `texto` pasa a ser
  opcional. `mayusculas`, `region` (elegir por la posición del texto), `centrar_en` y `encajar_en`
  + `margen` + `tamano_min` (baja la letra hasta que quepa). `patron`, `reemplazo` y `todos`
  cambian solo la parte que casa con una expresión regular, acotada por `grupo` si se pasa.
- **`set_legend_item`**: `columna_nueva`, `quitar` (deja la capa en el mapa), `posicion` y
  `despues_de`; la respuesta trae el `orden` leído de la leyenda.
- **`edit_symbol`**: `etiqueta` de una clase, `quitar=True` (quita una clase de valores únicos sin
  tocar los colores de las demás), `anadir_valores`, `encabezado`, y rásteres clasificados o por
  valores únicos.
- **Símbolos** en `set_single_symbology` y `edit_symbol`: `patron_linea` (discontinua, punteada,
  guion-punto o la lista en puntos), `trama` (relleno de líneas) y `estilo_marcador`.
- **`set_unique_values_symbology`**: `campos` (hasta 3, con `delimitador`), `clases` explícitas
  con varios valores, su etiqueta y su color, y `resto` para «todos los demás valores».
- **`set_raster_symbology`**: `cortes` explícitos, `etiquetas="auto"` y `"auto<"`,
  `conservar_colores=True` (cambia los cortes sin tocar la paleta) y `modo="rgb"` con `bandas`
  para la composición de color de un ráster multibanda. `set_graduated_symbology` admite también
  `cortes`.
- **`set_definition_query(anadir=True)`**: añade la condición con AND a la que ya hay y no la
  repite si ya estaba (`ya_estaba`).
- **`add_layer(si_existe="omitir"|"error")`**: no duplica una capa con el mismo nombre.
- **`move_layer(en_leyenda=True)`**: la entrada de leyenda sigue a la capa.
- **Prefijos `visible:` y `fuente:`** para elegir capa en cualquier herramienta y en el lote.
- **`audit_folder`**: `detalle=True` da el inventario completo de cada plano, y `exportacion`
  dice si cada uno está `al_dia`, `desfasada` o `sin_exportar` según las fechas del .mxd y su
  JPG/PDF.
- **`export_mxd_lote`**: devuelve `capas_rotas` (las que salen en el plano) con un `aviso`, y
  `si_capas_rotas="fallar"` no exporta ese documento. `corte_sin_cpu` corta un proceso que no
  consume CPU en vez de esperar el timeout entero.
- **README, «Recursos de la comunidad»**: enlaza la skill de HeyElowen para usar este MCP,
  [arcmap-mcp-skill](https://github.com/HeyElowen/arcmap-mcp-skill).

### Corregido
- **`add_layer` y `remove_layer` movían la extensión del data frame** (issue #8). ArcMap reencuadra
  a veces al quitar o añadir una capa y un plano ya encuadrado se exportaba recortado; con la
  2.16.0, quitar y volver a añadir una capa movía la escala ×1,10. Ahora las dos guardan la
  extensión antes de tocar la TOC y, si se movió, la devuelven a su sitio
  (`extension_restaurada: true`). Si cambió el CRS del data frame no se restaura a ciegas:
  `crs_cambiado`, y la extensión se fija con `set_extent`.
- **`edit_symbol` leía como sólido negro un relleno hueco** (issue #8). Un relleno «Hollow»
  (`esriSFSNull`) con un color vivo no pinta nada, pero la lectura miraba solo el color. Ahora el
  estilo manda: `sin_relleno: true`, `color_relleno: null`. Y el simétrico: pedir un
  `color_relleno` sobre un hueco respondía sólido y no se dibujaba; ahora pasa el estilo a sólido.
- **Un error en `set_labels`, `set_text_element` o `set_raster_symbology` dejaba la capa a medio
  cambiar.** Ahora se guarda el estado antes de tocar nada y se restaura si algo falla.
- **`set_labels` aceptaba una expresión con un campo que la capa no tiene**, o un campo sin
  calificar con una tabla unida (`[Nombre]` en vez de `[tabla.Nombre]`): ArcMap no dibujaba nada
  y la respuesta decía «activas». Ahora es error, con los campos válidos. Y ya no rechaza
  expresiones con corchetes dentro de un texto entre comillas (`[SUP] & " [ha]"`).
- **`set_labels` con `por_valor` dos veces sobre la misma capa daba `E_FAIL`**: las clases se
  buscaban por ID y no por posición.
- **`set_legend` y `set_labels` dejaban la letra por debajo de lo pedido al cambiar también la
  fuente** (8 → 8,25, 8,5 → 8,25), y una negrita sola movía el tamaño. El tamaño se pone ahora
  después de la fuente.
- **`edit_symbol`**: no leía la simbología de una capa rota (ahora lee y edita, y avisa); sobre
  unos valores únicos sin ninguna clase respondía `ok` sin cambiar nada (ahora es error); y no
  alcanzaba una clase cuyo valor era la etiqueta de otra (ahora manda el valor).
- **Una capa de la raíz con homónimas dentro de grupos era inalcanzable.** Ahora la ruta completa
  exacta manda en todas las herramientas que buscan capa.
- **`rename_layer` aceptaba `\`**, que deja la capa inalcanzable.
- **Los subprocesos del servidor se colgaban al arrancar** (`export_mxd_lote`, `audit_folder`,
  `describe_mxd`): heredaban el stdin del servidor, que es el pipe JSON-RPC del cliente. Ahora se
  lanzan con `stdin=DEVNULL`.
- **Los subprocesos del servidor abrían una ventana de consola cada uno** cuando el cliente arranca
  el servidor sin consola, y cada ventana robaba el foco. Ahora van con `CREATE_NO_WINDOW`, y un
  test lo vigila.
- **`export_mxd_lote` lanzaba los .mxd con marcos OLE con ArcMap abierto**, y el arcpy de fuera se
  colgaba arrastrando a los demás procesos. Ahora salen como fallidos con `marcos_ole`; con ArcMap
  cerrado se exportan como siempre. `execute_arcpy` tampoco lanza código que abra uno de esos
  documentos con `MapDocument`.
- **El vigilante de `export_mxd_lote` esperaba siempre 5 s** aunque el plano acabara en 1. Si
  `ARCMAP_PYTHON27` es un lanzador, el corte por CPU se desactiva y se avisa.
- **Los export borraban el plano viejo antes de tener el nuevo en su sitio**, y con el destino
  bloqueado por un visor o una carpeta sincronizada se podían perder los dos o quedar un temporal
  `.mcp-xxxx`. Ahora el viejo se aparta, entra el nuevo y solo entonces se borra; el movimiento se
  reintenta y, si algo queda, se da su ruta.
- **`describe_data` dejaba bloqueado el shapefile** (`.sr.lock`) hasta que pasaba el recolector de
  .NET. Ahora suelta el dataset al terminar.
- **La verificación de `save_mxd` esperaba 180 s** y parecía que el guardado había fallado. Ahora
  espera 60 s y el mensaje dice que el documento sí se guardó.
- **`save_mxd` podía sobrescribir la plantilla** de un documento nuevo nunca guardado.
- **El instalador registraba el servidor en una config que Claude Desktop no leía** cuando la app
  está instalada como paquete MSIX (instalador nuevo o Microsoft Store). Ahora se escribe en todas
  las rutas que existen, y la detección y la desinstalación también las tienen en cuenta.
- **Con el servidor nuevo y el add-in anterior, lo nuevo se ignoraba y respondía `ok`**
  (`set_text_element(x=5)` llegaba a borrar el título). El servidor pregunta la versión del add-in
  con `ping` y, si es anterior a la que exige el comando o el parámetro, responde
  `estado: addin_antiguo` con lo que hay que instalar.
- **`get_ole_tables`** desalineaba las tablas de Word 97 con celdas vacías (ahora las filas salen
  de las propiedades de párrafo del documento) y contaba los objetos anidados como copias
  antiguas. El lector de compound files ya no puede gastar gigas con un .mxd corrupto.
- **`copy_layout_elements`** daba las cajas del error con coma decimal; ahora, con punto.
- **`get_canvas_screenshot` se cortaba a 60 s** dentro del add-in aunque el servidor esperara más:
  ahora tiene el timeout largo de los export.
- **La ficha «Acerca de» contaba una herramienta de más** (un comando interno del puente).

### Cambiado
- **`remove_layer` y `repair_data_source` ya no adivinan entre capas homónimas**: con una igual en
  la raíz y otra en un grupo, piden la ruta anclada con `/` delante (`"/Límite"`,
  `"/Grupo/Límite"`), y sin ancla el error lista las rutas. Las demás herramientas siguen igual.
- **`audit_folder(detalle=True)`**: la lista `capas` de cada documento va al fichero de
  `detalle_completo`; en la respuesta quedan los recuentos y `capas_en_detalle`.
- **La lectura de simbología marca los símbolos de varias capas** con `capas_simbolo` (y
  `capas_borde`), en `edit_symbol`, en el inventario y en `compare_mxd`.
- **Los handlers trabajan sobre un `Documento`**, que puede ser el abierto en ArcMap o un .mxd
  abierto desde disco: es la base del modo disco. En vivo, sin cambio de comportamiento.
- **La descripción de `execute_arcpy` dice qué no hace**: lo hecho sobre `mxd` o `df` no se ve en
  ArcMap, y remite a la herramienta que encuadra, añade capas, simboliza o filtra.

### Conocido, sin arreglar
- **Una entrada de leyenda propia para un grupo de capas no se puede crear desde ArcObjects** en
  ArcMap 10.5 (cinco vías probadas). Lo que sí se puede: mostrar el nombre de la capa hija con
  `set_legend_item(mostrar_nombre=True)`.
- **La verificación de `save_mxd` puede no terminar** en algún plano sin marcos OLE, con causa sin
  identificar. El documento sí queda guardado y el mensaje lo dice.

## [2.16.0] - 2026-09-26

La tanda de los fallos que esperaban un repro. En vez de esperar a que volvieran a pasar en
uso real se buscaron a propósito, y se encontró la causa de todos: el «error del geoproceso
anterior», el WinError 10054, el `execute_code` que no volvía nunca y la caída de ArcMap en
Maplex. Además, `run_geoprocessing` puede correr fuera de ArcMap sin congelarlo.

Verificado en sesión viva: **231/231** en la regresión general, **16 pasadas seguidas** sin
una sola caída (8 en cada documento de prueba; antes caía 1 de cada 4-5), y `regresion_ddp.py`
**14/14**; **102 tests** sin ArcMap y 50 casos del runner. Cada bloque nuevo lleva control: con
la 2.15.0 falla en los mismos puntos.

### Añadido
- **`run_geoprocessing(fuera_de_arcmap=True)`**: el geoproceso corre con el arcpy de ArcGIS en
  otro proceso y ArcMap queda libre (medido con una cuadrícula de 640.000 polígonos: 26 de 26
  muestras respondiendo, frente a 10 de 13 dentro). Las capas de la TOC viajan por la ruta de
  su fuente (`capas_por_ruta`) y, si tienen definition query o selección, se niega en vez de
  procesar la fuente entera. `anadir_al_mapa` y `sobrescribir`. Arrancar el arcpy cuesta ~10 s
  fijos: para geoprocesos cortos, mejor dentro. Sin el parámetro, nada cambia.
- **`describe_mxd` cuenta los marcos OLE** (`marcos_ole`) sin abrir el fichero, y
  **`audit_folder`** no abre con ArcMap abierto los documentos que los tienen, y dice por qué.

### Corregido
- **La caída de ArcMap en `MaplexAnnotation.dll`** (+0xD76B, puntero nulo al redibujar el
  layout; también con la 2.14.0). ArcMap atiende mensajes mientras dibuja, y los comandos del
  puente entraban en mitad de un dibujado: 72 por pasada de la regresión, 14 de ellos
  `remove_layer`. Ahora, si hay un dibujado en curso, el comando espera a que termine (tope de
  20 s). Coste medido: 65 s por pasada de la regresión, 4,2 s como mucho por comando.
- **Los `.mxd` con marcos OLE dejaban colgado al arcpy de fuera** mientras ArcMap estaba
  abierto, y después ArcMap no terminaba al cerrarlo. La clase del marco OLE la sirve ArcMap
  desde su propio proceso: el arcpy de fuera le llamaba y la llamada no volvía. Era el
  `execute_code` de nueve minutos del incidente del 27 de agosto: dos objetos de Word fuera
  de la página. Ahora `execute_code` con documento, las tres de DDP y la verificación de
  `save_mxd` se niegan al momento y dicen dónde están los marcos.
- **`run_geoprocessing` devolvía el error del geoproceso anterior** con una tool inexistente:
  los mensajes del geoprocesador son del proceso, no de cada `GeoProcessorClass`. Se comprueba
  la firma con `Usage` antes de ejecutar (auditado contra las 977 tools de sistema: no rechaza
  ninguna llamada válida) y se vacían los mensajes. Los **parámetros de más**, que se ignoraban
  sin avisar, ahora son error.
- **WinError 10054 con requests de más de 1 MB**: el add-in contestaba y cerraba sin leer el
  resto, y Windows mandaba un RST en vez de la respuesta. El servidor ya no los envía y el
  add-in lee el resto antes de contestar y lo anota en el log.
- **`get_canvas_screenshot` con el mapa aún dibujando** (E_PENDING): reintenta desde el
  servidor, como los export (ADR-007).

### Conocido, sin arreglar
- Un `execute_code` que abre por ruta **otro** `.mxd` con marcos OLE sigue pudiendo colgarse
  con ArcMap abierto: el error de timeout lo explica y `describe_mxd` los cuenta antes.

## [2.15.0] - 2026-09-25

La tanda de mejoras que pedían las series de planos de montes y el montaje de un MXD real:
auditar lo que **sale en el plano**, etiquetas y símbolos sin rehacer la simbología, los
estilos `.style` del usuario, reordenar la TOC, servicios WMS, y avisar de las rutas
relativas que ArcMap **pierde al guardar** sin decir nada. Siete herramientas nuevas (66).

Verificado en sesión viva: **194/194** en la regresión general, dos pasadas seguidas en la
misma sesión de ArcMap, sobre un documento con Maplex; **84 tests** sin ArcMap. Cada bloque
nuevo lleva control, lo que tiene que fallar sin el arreglo: la simbología que no debe
cambiar al mover una capa o al tocar un borde, la galería de estilos que tiene que quedar
como estaba, y la copia del .mxd reabierta, que tiene que romper **exactamente** las capas
que se predijeron. `regresion_ddp.py`, sobre un mxd con Data Driven Pages de 26 páginas:
**14/14**, con el PDF con datos dentro y sin snapshot residual.

### Añadido
- **`set_labels`**: expresión, tamaño, color y halo de las etiquetas de una capa, y
  encenderlas o apagarlas. Modifica las clases que ya tiene la capa: con Maplex, sustituirlas
  por clases nuevas deja la capa sin etiquetas y sin error. Si no tiene ninguna, crea una con
  propiedades Maplex cuando el motor lo es. Devuelve el estado leído de la capa.
- **`set_single_symbology`**: un solo símbolo con los colores pedidos (relleno, borde, grosor,
  hueco, tamaño, transparencia). Forzar un color con la graduada llenaba la TOC con una entrada
  por entidad, y recargar la capa la traía con un color aleatorio.
- **`edit_symbol`**: cambia solo lo pedido de la simbología existente (única, valores únicos o
  rangos), sobre una copia del símbolo. Se niega a cambiar el relleno de todas las categorías
  a la vez, porque borraría la clasificación.
- **`list_style_symbols`** y **`apply_style_symbol`**: los símbolos de los `.style` (cargados
  o por ruta) y aplicar uno como símbolo único. Un `.style` que no estaba cargado se añade a
  la galería solo durante la llamada. El nombre no es único ni dentro de su categoría
  (`ESRI.style` trae dos «Verde» en «Predeterminado»): cada símbolo lleva su `id` y
  `id_simbolo` desempata.
- **`move_layer`**: recoloca una capa o grupo (antes o después de otra, o arriba o abajo de un
  grupo) moviendo el mismo objeto, así que conserva simbología, etiquetas y leyenda. Hasta
  ahora solo se podía quitar y volver a añadir.
- **`add_layer` con URL WMS**: conecta el servicio y enciende las `subcapas` pedidas (o todas)
  con sus grupos. Un WMS recién conectado las trae todas apagadas, y encender el padre no pinta
  nada. `visible=False` añade cualquier capa apagada.

### Cambiado
- **`audit_folder` separa lo que sale en el plano**: por capa, `visible_efectivo` (ella y sus
  grupos) y `en_plano`; por marco, `en_pagina`; en el resumen, `num_rotas_en_plano`. En siete
  planos reales, 335 capas rotas y solo 30 en el plano.
- **`audit_folder` funciona con ArcMap abierto.** La negativa venía de una medición de agosto
  que no se ha reproducido: con ArcMap abierto, y hasta congelado, el auditor abre en ~8,5 s.
  Ahora se corta tras dos timeouts seguidos.
- **Rutas relativas que se pierden al guardar.** Medido guardando y reabriendo: con *Store
  relative pathnames*, ArcMap 10.5 no escribe el workspace de una capa si la carpeta del .mxd
  más la ruta relativa del workspace llega a **260 caracteres**, y al reabrir queda
  `\fichero.shp`. No depende de la longitud del dato. `repair_data_source` avisa;
  `save_mxd` y `save_mxd_as` predicen las capas afectadas y, con `verificar` (o solos si la
  predicción encuentra algo), reabren lo guardado y listan las rotas nuevas.
- «Gómez» con tilde en la ficha «Acerca de» y en `Config.xml`.

### Corregido
- **Exportar justo después de cambiar etiquetas colgaba ArcMap** (ADR-007). Con E_PENDING, el
  add-in esperaba con `Application.DoEvents()` dentro del handler, que metía el redibujado en
  la llamada y con etiquetas no terminaba. Ahora devuelve al momento `dibujando: ` y el
  servidor reintenta fuera de ArcMap hasta `ARCMAP_ESPERA_DIBUJO` (120 s). `sonda_puente.py`
  y la regresión reintentan igual.

### Conocido, sin arreglar
- Caída de ArcMap 10.5 en `MaplexAnnotation.dll` (puntero nulo al redibujar el layout), 2 de
  4 pasadas el día 1 de la tanda y ninguna en las 4 siguientes. **No es de esta versión**: con
  la 2.14.0 publicada y su propia regresión cae igual (1 de 4 pasadas, misma dirección en
  `MaplexAnnotation.dll`). Pasa en ráfagas de cambios de la TOC con Maplex redibujando.

## [2.14.0] - 2026-09-25

Tres huecos que aparecieron editando series de planos de verdad: meter capas **sin que se
cuelen en la leyenda**, crear grupos, y cambiar lo que enseña una entrada de leyenda **sin
cambiarle el aspecto**. Además, el log dice por fin **quién tiene el puerto** cuando el puente
no puede arrancar.

Verificado en sesión viva: **114/114** en la regresión general, con 8 comprobaciones nuevas, y
56 tests sin ArcMap. La prueba de `en_leyenda=False` lleva control: una capa añadida después con
los valores por defecto **sí** entra en la leyenda (45 → 45 → 46 entradas), así que el AutoAdd
queda como estaba.

### Añadido
- **`add_group`**: crea una capa de grupo vacía, en la raíz o dentro de otro grupo, encendida o
  apagada. Con arcpy no se puede; hasta ahora había que guardar un grupo vacío existente como
  `.lyr` y usarlo de plantilla. Si ya hay una capa con ese nombre, lo crea igual y avisa.
- **`add_layer(..., en_leyenda=False)`** (y lo mismo en `add_group`): las leyendas de ArcMap
  traen activado «añadir capas nuevas», así que cada capa añadida entraba en la leyenda del
  plano y en uno que ya iba justo la desbordaba. Ahora se apaga solo mientras entra esa capa y
  se deja como estaba.
- **`set_legend_item`**: enciende o apaga el nombre de capa, el encabezado y las etiquetas de la
  entrada de una capa en la leyenda. Solo toca esos interruptores de `ILegendItem`: la vía de
  arcpy (`updateItem` con un estilo de ESRI.style) cambia también las fuentes, y en un plano real
  puso el nombre en negrita grande. La respuesta devuelve las fuentes **leídas** para que se vea
  que no han cambiado. Si la capa está en varias leyendas, no elige: se desempata con `leyenda`
  o `indice`.

### Cambiado
- **Log: el PID en cada carga de la extensión**, y cuando el puerto está ocupado, **qué proceso
  lo tiene** (PID, ejecutable y título de ventana, vía `GetExtendedTcpTable`). Antes el aviso
  pedía buscar un `<PID>` a mano, y en el log había más de cien fallos de puerto sin forma de
  distinguir un segundo ArcMap legítimo de uno zombi. Si el dueño no tiene ventana, el mensaje
  lo señala como zombi y da el `Stop-Process -Id` con el número real.
- Ese caso pasa de `[ERROR]` con traza a **`[WARN ]`**, y no suma al contador de errores del
  botón «Estado»: es previsto, y eran 260 de los 1.483 errores del log, tapando los de verdad.

## [2.13.0] - 2026-09-23

Lo que destapó el trabajo real de dos días con series de planos (lotes de 88 y de 149
documentos). El hilo común: **respuestas que dicen `ok` sin describir lo que ha pasado**.

Verificado el mismo día en sesión viva: 10 comprobaciones propias de esta versión (documento
«Sin título», cabecera coding, `result`, stdout en el error, aviso de capas rotas, `documento`
en el export, rechazo de `mxd=`) y **106/106** en la regresión general, en un documento con
servicios web, repetido en 12 pases sin un fallo. 38 casos del runner y 51 tests sin ArcMap.
**No verificado:** el reintento por E_PENDING, porque el fallo no apareció en ninguno de los
pases (el log no registra ni uno).

La regresión corrige de paso su propia aserción de capas rotas, que comparaba el RECUENTO de
arcpy con el de ArcObjects: no cuentan lo mismo (arcpy da por rota una capa de servicio web
sin `dataSource`; ArcObjects cuenta tablas que `ListLayers` no ve). Ahora, si el recuento no
cuadra, decide por nombre y solo con capas con fuente en disco.

### Añadido
- **Ficha «Acerca de» renovada**, con los tokens reales de pedralcg.dev (verde bosque, tierra,
  salvia, radios e Inter, tomados de la web desplegada) en vez de una versión aproximada de la
  paleta. Cabecera como la de la web, botones primario y secundario, y tres bloques nuevos
  pensados para quien no es técnico: **estado de la sesión** (puente activo o parado con su
  puerto, autoarranque, Python 2.7 y ruta del log), **ejemplos de qué pedirle al asistente** y
  **enlaces** a cómo actualizar, catálogo, novedades e incidencias. Foco visible, iconos
  ocultos a lectores de pantalla y una columna en pantallas estrechas. Corrige además el número
  de herramientas: contaba 2 sin puente y con `export_mxd_lote` son 3, así que decía 57 en vez
  de 58. Un test ata ahora esa constante a la lista del servidor.
- **`export_mxd_lote`**: exporta a JPG o PDF una lista de .mxd del disco, **un proceso
  `python.exe` por documento**. Es la única vía fiable: un proceso arcpy que ya ha
  exportado un layout no vuelve a exportar otro (medido el 2026-09-22 sobre planos de
  94-141 capas: sale el primero y fallan los siguientes, haya guardado o no). No usa el
  puente y funciona con ArcMap abierto. Exporta a un temporal y mueve al final; devuelve
  bytes y `sobrescrito` por documento, y no se fía del `ok` del hijo: comprueba que el
  fichero existe, tiene tamaño y es de esta pasada. Probado sobre tres planos entregados:
  salen **idénticos byte a byte** a los del 22-sep.

### Corregido
- **`describe_mxd` detecta ArcMap instalado en cualquier ruta** (issue #1). Solo miraba las
  carpetas por defecto de Program Files: con ArcGIS Desktop 10.8 en `D:\软件安装\Desktop10.8\`,
  `version_arcmap_local` salía `null` y el veredicto quedaba en «indeterminado» sin decir por
  qué. Ahora manda el registro (`HKLM\SOFTWARE\[WOW6432Node\]ESRI\Desktop*`, el mismo criterio
  que `install.ps1`), prefiriendo las claves cuyo `InstallDir` existe y ordenando las versiones
  como números; las carpetas por defecto quedan de respaldo. La respuesta trae
  `version_arcmap_local_fuente`, y si no se detecta, el `motivo` lo dice con todas las letras
  en vez de un `null` que se leía igual que «se comparó y no salió nada». Gracias a quien lo
  reportó, que además confirmó que el add-in funciona en 10.8.
- 🔴 **«Detener» ya libera el puerto de verdad.** En .NET Framework los sockets nacen
  heredables, y `RuntimeLocalServer.exe` (un proceso de Esri que ArcMap lanza por su cuenta
  unos segundos después de abrir) se llevaba una copia del socket de escucha. Tras «Detener»,
  el 27179 seguía en LISTENING a nombre de ArcMap, las conexiones se quedaban colgadas y el
  siguiente «Iniciar» fallaba con *«Solo se permite un uso de cada dirección de socket»*.
  Reproducido y corregido el 2026-09-23: el socket de escucha y las conexiones aceptadas se
  marcan como no heredables. Con el arreglo, el puerto queda libre en menos de 2 s y el puente
  vuelve a arrancar. Muy probablemente es la raíz del puerto cogido del 2026-08-27, que hasta
  ahora se atribuía a un handler bloqueado.
- 🔴 **El instalador ya no deja los clientes IA apuntando a la carpeta del ZIP.** Registraba
  la ruta desde la que se ejecutaba: quien descomprimía el ZIP en Descargas y luego borraba
  esa carpeta se quedaba con un servidor que no arrancaba, y el fallo salía en una sesión
  posterior como `CONNECTION_CLOSED`. Hasta ahora solo había un aviso. Ahora, instalando
  desde un ZIP, el paquete se **copia a `C:\mcp\arcmap-mcp`** y se registra esa ruta; la
  carpeta del ZIP se puede borrar. `-Destino` elige otra ubicación. Un clon git se usa donde
  esté, y si `C:\mcp\arcmap-mcp` ya es un clon git, un ZIP no lo pisa: se para con un
  mensaje claro. Probado bajo PowerShell 5.1: copia, protección, y verificación con la
  carpeta del ZIP ya borrada. README, INSTALL, LEEME, `ACTUALIZAR.bat` y el aviso de versión
  nueva del add-in lo explican ya así: ese aviso mandaba a `ACTUALIZAR.bat` (git pull), que a
  quien descargó el ZIP no le sirve.
- 🔴 **Argumentos desconocidos se rechazan en TODAS las tools.** FastMCP los tiraba en
  silencio: `export_jpg(salida=..., mxd=<otro plano>, resolucion=230)` exportó el
  documento abierto —otro monte, otro plano— con `ok: true`. Ahora es un error que nombra
  los argumentos sobrantes y los admitidos, y el schema anuncia `additionalProperties:
  false`. Toca internos de FastMCP (`_tool_manager`, `fn_metadata`); un test lo vigila.
- **Los export dicen QUÉ han exportado** (`documento` en la respuesta de `export_pdf`,
  `export_jpg` y `export_view_png`).
- **`execute_arcpy` devuelve el `stdout` también cuando falla.** Un bucle que moría en el
  5º documento no decía que los cuatro primeros ya estaban guardados. Si el fallo es un
  `UnicodeError`, la respuesta trae una `pista` (casi siempre `str(ex)` sobre un mensaje
  con tildes).
- **`execute_arcpy` tolera `# -*- coding: utf-8 -*-`** en las dos primeras líneas (antes:
  `SyntaxError: encoding declaration in Unicode string` sin ejecutar nada). La línea se
  blanquea, no se borra, para que los números de línea del traceback sigan casando.
- **`execute_arcpy` arranca con un documento «Sin título»**: `df` vale `None` en vez de
  morir en el preámbulo con `NameError` y `ping` en verde.
- **`result` en minúscula se devuelve**, con `aviso_result`. Es la convención del MCP de
  ArcGIS Pro, y volvía `null` con el valor calculado y tirado.
- **El aviso de capas rotas ya no habla de otro documento.** Salía en las 20 llamadas de
  una sesión que editaba otros .mxd por ruta, nombrando las capas rotas del documento
  abierto —que no se tocó—. Dos cambios: `MAP`/`mapping` ya no fuerzan la copia del
  documento (el runner los inyecta siempre, así que no indicaban nada), y el runner omite
  el aviso si el código no usó la copia (`mxd`/`df` no nombrados, o reasignados). Cuando
  sale, nombra el .mxd y lista 5 capas en vez de 10.
- **`set_raster_symbology` dice cuándo ha calculado estadísticas.** Desde la 2.12.0 las
  calcula si faltan (estirado y clasificado), y eso deja huella en el fichero: los
  **píxeles no cambian** (checksum de GDAL idéntico), pero ArcMap guarda al liberar el
  ráster mínimo/máximo/media/desviación como metadatos DENTRO del TIFF y el histograma en
  un `.aux.xml`. En un TIFF de 2 GB son ~50 s la primera vez y +269 KB; después es
  instantáneo, y en una carpeta sin escritura se recalculan cada vez. Se mantiene el
  comportamiento (es información derivada e invariable, no una reclasificación), pero ya no
  es mudo: la respuesta trae `estadisticas_calculadas` con bandas y segundos.
- **E_PENDING en los export** (`0x8000000A`, el mapa sigue dibujando): hasta 3 intentos
  bombeando mensajes de ArcMap entre medias, y si no, un error que dice qué hacer. ⚠️
  **Esto TAPA EL SÍNTOMA, no explica la causa**: el disparador sigue sin identificarse
  (tres hipótesis probadas y refutadas el 2026-09-21). Que nadie lo lea como entendido.

## [2.12.0] - 2026-09-20 (sin etiqueta propia: se publica dentro de la 2.13.0)

Revisión completa del código. Un defecto grave y silencioso, una veintena de tamaño
medio y una pasada de documentación. Se escribió **con ArcMap cerrado** y se probó en
sesión viva el **2026-09-21**: el bloque «revisión 2026-09-20» de
`tests/regresion_sesion_viva.py` dio 75 de 77. De los dos fallos, uno era de la propia
aserción del test (comparaba las capas rotas de la copia contra cero, no contra las que
la sesión ya tenía rotas de origen) y el otro, el del multivalor, queda corregido abajo.
Probar en vivo destapó además el defecto de las **workspace factories**, que no era nuevo
pero sí invisible. La regresión creció a **105 comprobaciones**, y la aserción defectuosa
quedó corregida midiendo la línea base de capas rotas de la sesión en vez de exigir cero.

El arreglo grave está además verificado **donde se manifestaba**: sobre un mxd de producción
real de 36 capas con *Store relative pathnames*, `list_ddp`, `goto_ddp_page` y `export_ddp`
dan `snapshot_via: disco_junto_al_original`, **cero capas rotas añadidas**, un PDF de 2 MB con
datos dentro —páginas con cuadrículas de coordenadas distintas, o sea atlas paginado de
verdad— y ningún `~arcmap-mcp-snap_*.mxd` residual. Eso vive en el nuevo
`tests/regresion_ddp.py` (14 comprobaciones), separado del otro script a propósito: el atlas
exige un documento de producción y la regresión general **modifica** el documento abierto.

Verificado en vivo: el arreglo de las rutas relativas (`snapshot_via:
disco_junto_al_original`, cero capas rotas *por la copia*, sin `~arcmap-mcp-snap_*.mxd`
residual), la simbología, los exports, `save_mxd_as`, el desempate de capas homónimas y
los avisos de `execute_arcpy`. El resto —cajetín agrupado, join con tabla unida, ESC en un
export, el CRS cruzado en `zoom_to_layer` y el modo estirado de ráster— se comprobó en vivo
el 2026-09-23, ya sobre la 2.13.0.

### Corregido — grave
- **La copia del `.mxd` rompía los documentos con rutas relativas.** Desde la 2.6.0
  `execute_arcpy`, `list_ddp`, `goto_ddp_page` y `export_ddp` trabajan sobre una copia del
  documento hecha en `%TEMP%`. Un `.mxd` con *Store relative pathnames* copiado a otra
  carpeta abre con **todas sus capas rotas** (reproducido en aislado con arcpy: con rutas
  relativas `ListBrokenDataSources` devuelve la lista entera; con absolutas, ninguna). Y no
  fallaba: `export_ddp` sacaba el atlas con su leyenda, sus marcos y ni un dato dentro.
  Ahora se lee `IMxDocument.RelativePaths`; con rutas relativas la copia se deja **junto al
  original** (`~arcmap-mcp-snap_<guid>.mxd`, oculta, borrada al terminar), y si esa carpeta
  no deja escribir se serializa desde ArcMap — **nunca** se cae a `%TEMP%`. Si la casilla
  no se puede leer se asume «relativas», que es el lado seguro. La respuesta trae
  `snapshot_via` y `capas_rotas_en_copia` (con `aviso_capas_rotas` si no es cero), para
  que si el fallo vuelve por otro camino no vuelva a ser mudo.
  - **Efecto lateral nuevo, a sabiendas:** con rutas relativas se escribe un fichero
    efímero en la carpeta de trabajo del usuario (y, si está sincronizada, viaja un
    instante a la nube). Los restos de una sesión que muriera a mitad se barren solos:
    más de 1 día junto al documento, más de 7 en `%TEMP%\arcmap-mcp`.
  - De paso: la copia de un `.mxd` de **solo lectura** heredaba el atributo y no se podía
    borrar, así que se acumulaba una por llamada. Pasaba también antes, en `%TEMP%`.
- **`audit_folder` no servía en carpetas con ñ o tilde.** `auditor_mxd.py` recibía la ruta
  en cp1252 (Python 2 en Windows), `json.dumps` la leía como UTF-8 y reventaba **fuera** del
  `try`: stdout vacío y un `"sin salida"` por documento. El «nunca lanza» del docstring era
  falso; ahora es cierto. Los errores de arcpy salen además legibles, no como `repr()`.
- **Los cursores COM no se liberaban** en `get_layer_features`, `get_unique_values`,
  `count_features` ni en el zoom a la selección. `get_layer_features` salía al llegar al
  límite con el cursor abierto a mitad de tabla. El lock duraba hasta que pasara el GC.
- **El relay cortaba antes que el add-in.** `export_pdf`, `export_jpg`, `export_view_png` y
  las tres de Data Driven Pages esperaban 60 s en el relay mientras el add-in les daba
  1800: un plano de un minuto largo recibía un «puente ocupado» falso con el export en
  marcha. Y `ARCMAP_GP_TIMEOUT` (1800) **empataba** con los topes del add-in, así que ganaba
  el corte mudo de socket: justo lo que el par 930/900 de `execute_arcpy` evita. Regla
  única ahora: el relay espera siempre más que el add-in, y un test lee los topes del `.cs`
  y falla si alguien los empata. Variables nuevas: `ARCMAP_FONDO_TIMEOUT` (2760, DDP y
  ambientales), `ARCMAP_SAVE_TIMEOUT` (630) y `ARCMAP_EXEC_SESION_TIMEOUT_CLIENTE` (1560,
  `execute_arcpy` con `serializar_sesion`). `ARCMAP_GP_TIMEOUT` pasa a 1860. En el add-in,
  guardar el documento pasa de 60 a 600 s y `calculate_geometry` entra en los comandos largos.

### Corregido
- `execute_arcpy`: mezclar `print "Número"` con un `print` de unicode perdía el resultado de
  un código que había ido bien (`StringIO` de Py2); `sys.exit()` dejaba la llamada sin
  salida; un `RESULT` con cadenas en cp1252 (`os.listdir`) no se podía serializar.
- `export_ddp` descartaba **en silencio** los `valores` que no casaban con ninguna página:
  un plano que falta sin aviso. Ahora vuelven en `valores_no_encontrados`.
- `run_geoprocessing`: una lista en `params` llegaba al geoproceso como texto JSON
  (ERROR 000732 en Merge/Union). Ahora es un multivalor. Un objeto JSON es error claro.
- **Las workspace factories se instanciaban con `new XxxWorkspaceFactoryClass()`**, que lanza
  `InvalidCastException` («no se puede convertir un objeto de tipo `System.__ComObject` al
  tipo `...WorkspaceFactoryClass`») cuando el RCW no puede castear el objeto COM registrado.
  Se llevaba por delante **todo** lo que abre un workspace —`add_layer`, `describe_data`,
  `list_feature_classes`, `set_workspace`— y, una vez roto, hasta cerrar ArcMap.
  - **No es un defecto nuevo.** Medido el 2026-09-21 sobre la **2.11.0** compilada del commit
    `714865f`: aparecen igual las dos caras, `FileGDBWorkspaceFactory` y
    `ShapefileWorkspaceFactory`. Afecta por tanto a **todas las versiones anteriores**.
  - **Lo dispara el trabajo acumulado en la sesión, no una llamada concreta.** En una sesión
    recién abierta las dos factories funcionan; empiezan a fallar tras un pase completo de la
    regresión, y cuál de las dos cae depende de lo que se haya usado. Probadas de una en una,
    seis hipótesis —geoproceso correcto, geoproceso fallido, `execute_arcpy`, un pase del
    script, número de operaciones, ruta con tildes— salieron todas limpias, así que no hay un
    disparador único identificado.
  - No se había visto porque la regresión **no cubría geodatabases** y porque nunca se
    lanzaba dos veces en la misma sesión. El primer caso de gdb se añadió ese día, al probar
    el multivalor, y saltó enseguida.
  - Ahora la factory se activa **por ProgID** (`Type.GetTypeFromProgID` + `Activator`), que
    pide el objeto por su interfaz y no pasa por ese cast. Por ProgID y no por CLSID a pelo
    para no fijar en el código GUIDs que solo viven en el registro de ArcGIS Desktop.
  - Verificado: **siete pases** de la regresión en una sola sesión sin un solo cast, y
    `add_layer` y `describe_data` de shapefile y de geodatabase vivos al terminar. Los tres
    casos de geodatabase están ya en la regresión.
- **Una capa de la TOC dentro de un multivalor se resolvía a una ruta sin extensión**, así
  que seguía dando el mismo ERROR 000732 que el arreglo anterior venía a quitar: el
  `IDatasetName.Name` de un shapefile es `parcelas`, no `parcelas.shp`, y
  `Merge C:\dir\a;C:\dir\b` no abre nada. Lo destapó la regresión en vivo del 2026-09-21
  —el único defecto real de los dos fallos— y estaba aislado en cuatro pruebas: el
  multivalor y el entrecomillado de rutas con espacios funcionaban, y una lista de rutas
  extensionless fallaba igual **sin** pasar por la resolución, que es lo que señaló a
  `DataAccess.RutaFuente`. Ahora la ruta lleva la extensión que el dataset tiene de verdad
  en disco, y solo si está: una feature class de geodatabase, un ráster (cuyo nombre ya
  trae el `.tif`), un GRID de ESRI y una capa **rota** se devuelven intactos.
  - Afectaba a `Merge`, `Union`, `Intersect` y a cualquier geoproceso multivalor **con
    capas del mapa**; con rutas escritas a mano no, que es como se había usado hasta ahora.
  - `list_layers` y `get_layer_info` informaban esa misma ruta sin extensión, o sea que
    copiar la `fuente` y pegarla en `params` reproducía el fallo. Ya la dan abrible, y las
    dos pasan por la misma función en vez de componer la ruta cada una por su lado.
  - Una ruta sin extensión **escrita a mano** sigue fallando, a propósito: es la entrada
    explícita de quien llama, y completarla sería adivinar.
- Los textos **dentro de un grupo** del layout (el cajetín agrupado) no se listaban ni se
  podían cambiar con `set_text_element`.
- Un data frame **vacío** hacía fallar `list_layers` con un error COM, y `run_geoprocessing`
  aunque todos sus argumentos fueran rutas.
- `set_raster_symbology` validaba `transparencia` **después** de cambiar el renderer y sin
  avisar a la leyenda: el bug de la 2.4.3. El modo estirado no aseguraba estadísticas.
- `set_unique_values_symbology` ignoraba la definition query, traía geometría y ordenaba
  1, 10, 11, 2. Las dos simbologías vectoriales no encontraban campos de una tabla unida.
- `list_broken_data_sources` recorría todos los data frames y `repair_data_source` solo el
  activo: una capa rota de un data frame secundario se listaba y no se podía reparar.
- El zoom a una capa o a su selección no reproyectaba al CRS del data frame.
- Exports: cancelar con ESC **borraba el fichero que ya existía**; `plano.jpeg` acababa en
  `.jpeg.jpg`; `dpi: null` reventaba y no había techo.
- Al vencer un timeout se mataba al runner pero no a su árbol de procesos (el `Kill()` de
  net45 deja vivo al nieto; comprobado). `runner.py` se extraía siempre al mismo fichero, y
  dos versiones del add-in se lo pisaban.
- `add_layer` enmascaraba el error real de una feature class con el de un ráster inexistente.
- **Instalador:** el stderr de `claude mcp remove` tumbaba la instalación en PowerShell 5.1;
  se anunciaba «registrado» sin mirar el código de salida; un JSON con comentarios abortaba
  todo (o perdía los comentarios en pwsh 7); el `.bak` único se pisaba a la segunda pasada;
  la desinstalación dejaba registro y temporales; aceptaba ArcMap 10.4, donde no carga.
- El Python 2.7 estaba fijo a `C:\Python27\ArcGIS10.5` en tres sitios del add-in: en
  10.6–10.8 `execute_arcpy` fallaba sin `ARCMAP_PYTHON27`. Ahora se busca por el registro.

### Cambia — léelo antes de actualizar
- **Un nombre de capa ambiguo es ERROR**, no «la primera que encuentre» (también en
  `remove_layer`). `list_layers` da la `ruta` de grupo de cada capa (`Grupo/Capa`) y esa
  ruta vale como identificador en cualquier tool. Dos capas homónimas en el **mismo**
  grupo se numeran (`Parcelas#1`, `Parcelas#2`). Lo mismo con dos textos de layout
  homónimos: `set_text_element` los lista numerados y se desempata con `grupo` o `indice`.
  - Estos dos desempates **no estaban en el primer arreglo**: los exigió la verificación
    adversarial, que demostró que sin ellos dos capas (o dos textos) idénticos quedaban
    inoperables para todas las tools, `remove_layer` incluida. La misma pasada cazó que
    una fecha ISO en `run_geoprocessing` caía en el error nuevo de «parámetro no
    admitido» (Newtonsoft la convierte en token `Date`), y que matar el árbol de procesos
    de un runner exige comprobar antes que el PID sigue siendo suyo (hora de arranque),
    porque Windows los reutiliza.
- **`save_mxd_as` ya no sobrescribe por defecto** (`sobrescribir=False`). Al regenerar una
  serie de `.mxd` hay que pasarlo. Los export sí pisan por defecto, y lo dicen
  (`sobrescrito`).
- **La rampa por defecto de `set_graduated_symbology` pasa de HSV a CIE Lab**, como en
  ráster desde el 2026-09-04. Una serie antigua reexportada saldrá con otros colores; para
  reproducirla, `algoritmo="hsv"`.
- Un color mal formado es error (antes caía a la rampa por defecto sin decirlo). Se admite
  `"#RRGGBB"`.
- `get_unique_values` corta a `max_valores` (1000) y lo dice con `truncado`;
  `get_layer_features` exige `limite` entre 1 y 5000.
- Las cinco ambientales no pisan una salida existente salvo `sobrescribir=true`, y lo
  comprueban **antes** de gastar el geoproceso.

### Añadido
- `ping` dice `estado: "ocupado_tras_timeout"` cuando un comando venció su espera y sigue
  corriendo en ArcMap, en vez de informar «libre» y encolarse detrás.
- El log rota a los 5 MB. «Acerca de» deriva el número de herramientas del código (57).
- `tests/test_runner_py27.py`: el runner y el auditor bajo el Python 2.7 de ArcGIS, sin
  importar arcpy. La suite pasa de 15 a 41 tests.

### Documentación
- Fuera las 48 herramientas (son 57), el parámetro `paginas` de `export_ddp` que nunca
  existió, los modos ADD/REMOVE de `select_by_attribute`, la «IP del otro equipo» como
  acceso remoto y la nota de que no había bookmarks. Timeouts documentados como son.

## [2.11.0] - 2026-09-11 (sin etiqueta propia: se publica dentro de la 2.13.0)

Instalada y verificada contra ArcMap vivo el mismo dia: 40/40 en
`tests/regresion_sesion_viva.py` —con el caso negativo (`modo unico` sin `valores`)
fallando como debe— y el `.lyr` de grupo comprobado a ojo, con sus dos subgrupos,
nombres, colores y transparencias en una sola llamada.

### Corregido
- **La version del `.csproj` iba por detras de la del `config.xml`** (2.10.1 vs 2.11.0), y
  como `ping` reporta la del ensamblado, el puente decia 2.10.1 con el DLL nuevo cargado.
  Es la trampa de siempre: la version que responde no prueba que build corre. Ahora van
  juntas; hasta reinstalar el paquete, la prueba buena es de comportamiento (si
  `add_layer` devuelve `es_grupo`, es el nuevo).

### Anadido
- **`apply_symbology_from_layer` acepta capas RASTER.** Hasta ahora las rechazaba de plano
  ("Solo capas de entidades admiten simbologia desde .lyr"), y eso dejaba sin camino a los
  renderers que ninguna tool sabe construir: valores unicos, colormap, RGB compuesto.
  `set_raster_symbology` solo clasifica o estira, y sobre un raster **categorico** —una mascara
  0/1/2, una reclasificacion, un `paletted` traido de QGIS— la clasificacion falla con `E_FAIL`
  porque no hay histograma que cortar. Caso que lo destapo: las seis cuencas visuales de un
  estudio paisajistico (2026-09-11), que hubo que aplicar rodeando el add-in por
  `run_geoprocessing("management.ApplySymbologyFromLayer")`.
  - El renderer se **clona y se reencaja** en el raster de destino (`Raster` + `Update()`): un
    `IRasterRenderer` lleva dentro el raster sobre el que se construyo, y sin eso el clon
    pintaria contra el dato del `.lyr`.
  - **La transparencia del `.lyr` viaja tambien** (en entidades se sigue copiando solo el
    renderer). En un raster de visibilidad la opacidad es lo que deja ver la ortofoto debajo.
  - La respuesta dice `tipo`, `renderer` y la `transparencia` aplicada.

- **`set_raster_symbology` gana el modo `unico`** (valores unicos). Es el modo de un raster
  CATEGORICO —mascara de visibilidad, FCC binario, reclasificacion, `paletted` de QGIS—, donde
  el clasificado falla con `E_FAIL` porque no hay histograma que cortar y donde clasificar
  seria mentir sobre el dato.
  - `valores` es obligatorio: no se deducen del raster. Un raster grande no tiene por que
    tener tabla de atributos, y adivinarlos seria inventar la leyenda.
  - `transparentes` pinta esos valores SIN color (NullColor) y sin entrada en la leyenda. Es
    la traduccion exacta del `paletted` de QGIS, donde lo que no esta en la paleta queda
    transparente. **Sin esto el valor de fondo tapa el mapa**, y en una mascara de visibilidad
    el fondo es el 90 % del raster.
  - Sin `colores`, paleta categorica por el circulo cromatico (distinguir, no ordenar), misma
    decision que en `set_unique_values_symbology`.

- **`transparencia` (0-100) en cualquier modo de `set_raster_symbology`.** La opacidad 0,6 de
  QGIS es `transparencia=40`. En un raster tematico la opacidad es lo que deja ver la ortofoto
  debajo, no un adorno.

- **`add_layer` acepta `.lyr`, incluido el de GRUPO**, y un parametro `nombre` para la capa.
  Los dos huecos obligaban a rodear el puente: el nombre, por `MakeRasterLayer` via
  `run_geoprocessing`; el grupo, arrastrando el `.lyr` a mano, porque no hay tool que cree
  grupos. Un `.lyr` de grupo reproduce de una vez el arbol de un proyecto de QGIS con sus
  nombres, colores, transparencias y visibilidades por rama.

- Simbologia raster de las clases: paleta explicita por clase, etiquetas de leyenda y algoritmo
  de interpolacion de rampa (trabajo del 2026-09-04, ver comentarios de
  `RasterSymbologyHandlers.cs`).

### Sin arreglo posible (documentado, no pendiente)
- **La cabecera de la leyenda de un raster queda en `Value`.** ArcObjects la fija en el
  `Update()` del renderer y despues es de solo lectura: `Heading[0] = "..."` devuelve
  `E_INVALIDARG` y por `ILegendInfo.LegendGroup[0].Heading` tampoco. Se quita en el elemento
  de leyenda del layout.

## [2.10.1] - 2026-08-28 (sin etiqueta propia: se publica dentro de la 2.13.0)

El ArcMap zombi del 2026-08-27, diagnosticado de verdad. **Tampoco se etiqueta.**

### Corregido
- **`WaitForExit()` sin argumentos podia colgar el puente para siempre**
  (`PythonHandlers.RunJob`, camino de exito). Esa llamada no espera a que muera el hijo —ahi
  ya murio— sino al **EOF de los dos pipes**, y un NIETO que heredo los descriptores y sigue
  vivo lo impide indefinidamente; arcpy lanza procesos auxiliares, asi que el nieto no es
  hipotetico. El handler no volvia, el `finally` que suelta el gate no llegaba, y el puente
  quedaba inservible. **Reproducido en aislado** con `cmd` y un nieto por `start /b`: sobre
  .NET Framework 4.8 el hijo murio a los 0,0 s y `WaitForExit()` bloqueo 12,1 s, exactamente
  la vida del nieto. (Sobre .NET 8 NO se reproduce: el add-in es net45, asi que la prueba
  solo vale sobre .NET Framework.) Ahora se acota a 10 s y, si no hay EOF, se sigue avisando
  en el log: perder unas lineas de stderr es barato, colgar el puente no.
- **`Stop()` no liberaba el puerto.** Cerraba el listener pero **no las conexiones ya
  aceptadas**, y una conexion viva mantiene ocupado el 127.0.0.1:27179. El 2026-08-27 eso
  dejo el puerto cogido por un ArcMap que ya habia descargado su extension, y las instancias
  siguientes fallaban con "Solo se permite un uso de cada direccion de socket". Ahora se
  cierran, lo que ademas desbloquea a los clientes que esperaban una respuesta que no iba a
  llegar (los `CloseWait` que se vieron en el puerto eran eso, no una fuga aparte).
- **Al parar el puente se terminan los runners arcpy vivos.** Un runner vivo impide que
  ArcMap acabe de salir, y de ahi nace el zombi: proceso en memoria, sin ventana, con el
  puerto cogido. Se registran por PID y no por objeto `Process`, porque el `Process` muere
  con su `using` y el registro tiene que sobrevivirle.

### Cambiado
- **Docstring de `ping` puesto al dia.** Seguia diciendo que "mientras ArcMap esta ocupado,
  `ping` TAMPOCO puede responder", y eso dejo de ser cierto en 2.9.0: `ping` no pasa por el
  candado y contesta al instante con `comando_en_curso` y `ocupado_desde_s`.

### Nota sobre el diagnostico anterior
Lo que se habia escrito del incidente —"el timeout mata al runner pero no libera la bandera"—
**era falso, y el log del dia lo desmiente**: `ARCMAP_EXEC_TIMEOUT` son 900 s y la extension se
descargo a los 9 min 22 s, o sea que el timeout **nunca llego a actuar**, y no hay ninguna linea
de "supero el timeout". El `busy` de aquellos nueve minutos era el candado funcionando sobre un
runner atascado. El zombi no nacia de una bandera mal liberada, sino de un cierre que no cerraba
ni las conexiones ni el runner.

## [2.10.0] - 2026-08-28 (sin etiqueta propia: se publica dentro de la 2.13.0)

El puerto deja de estar clavado y la documentacion deja de prometer un bind que no
existe. **Tampoco se etiqueta**, por la misma decision que la 2.9.0.

### Anadido
- **`ARCMAP_BRIDGE_PORT` en el add-in.** El puerto era una constante compilada
  (`Port = 27179`), y eso tenia una consecuencia que no se vio hasta sufrirla: cuando una
  instancia de ArcMap se queda **zombi** —viva y respondiendo, pero sin ventana principal
  que cerrar— sigue sujetando el puerto, y **sin alternativa ningun ArcMap nuevo puede
  levantar el puente**. El sistema entero se quedaba sin via de escape hasta matar el
  proceso por PID. Ahora el add-in lee la variable del entorno del usuario (definirla
  ANTES de abrir ArcMap) con el **mismo nombre que ya usaba el servidor Python**, de modo
  que una sola variable mueve los dos extremos. Se admite 1024-65535; un valor invalido se
  ignora, se avisa en el log y se vuelve al 27179. Cambiar el puerto **no saca nada de
  local**: se sigue escuchando solo en loopback.
- El error de "no se pudo arrancar el servidor" ahora **nombra las dos salidas** (otro
  puerto, o matar el ArcMap zombi) en vez de preguntar si el puerto esta ocupado y dejar
  ahi al usuario.

### Corregido
- **El instalador dice que ruta registra, y avisa si es efimera.** `install.ps1` graba en los
  clientes MCP la ruta desde la que se ejecuta (`$PSScriptRoot`), que es lo correcto desde el
  repo y una trampa desde una copia de usar y tirar: **una prueba secuestra la configuracion
  global de verdad**. El 2026-08-27 se instalo desde el ZIP de `empaquetar.ps1` extraido en el
  Escritorio; al borrar esa carpeta, el servidor MCP quedo apuntando al vacio, arrancaba y moria
  al instante, y el sintoma no aparecio hasta la sesion siguiente como `CONNECTION_CLOSED`,
  lejisimos de su causa. Antes solo se anunciaba "servidor arcmap registrado", sin la ruta.
  Ahora se imprime siempre, tambien en el resumen y en `-SoloVerificar`, y salta un aviso si el
  repo esta bajo Escritorio, Descargas o Temp, o si la carpeta se llama `<algo>-main`/`-master`
  (el nombre que pone GitHub al "Download ZIP"). Probar un ZIP sigue siendo legitimo: lo que hay
  que recordar es **reinstalar desde la ubicacion estable despues**.

### Cambiado
- **El bind se queda en `IPAddress.Loopback` como decision explicita, no como pendiente.**
  Se evaluo abrirlo (el README describia acceso remoto y el add-in no lo permitia) y se
  descarto: `execute_arcpy` es ejecucion de codigo arbitrario sin autenticacion, sin
  usuarios y sin TLS, asi que el loopback es la unica barrera que hay. Y sobre todo es
  **innecesario**: un tunel SSH o Tailscale con reenvio de puerto termina en el
  `127.0.0.1` del destino, o sea que ya alcanza este listener sin abrir nada, y encima
  cifra y autentica. Queda escrito en el codigo para que no se "arregle" mas adelante.
- **Documentacion corregida donde prometia lo que no hacia.** El comentario de
  `src/arcmap_mcp_server.py` decia que para un ArcMap remoto se exportara
  `ARCMAP_BRIDGE_HOST=<IP-del-equipo>`, cosa que **no puede funcionar** porque en esa
  interfaz no escucha nadie. Ahora dice lo que hay: tunel al loopback del destino, y
  `ARCMAP_BRIDGE_HOST` solo si el extremo local del tunel no es 127.0.0.1. Actualizados
  tambien README, `docs/INSTALL.md` y `.env.example`.
- `install.ps1` y los dos scripts de `tests/` dejan de clavar el 27179 y siguen la
  variable, para no dar "conexion rechazada" contra un puente que si esta vivo.

## [2.9.0] - 2026-08-27 (sin etiqueta propia: se publica dentro de la 2.13.0)

Simbologia de raster, auditoria de carpetas y errores que enseñan. **Nada de esto se
etiqueta en GitHub hasta cerrar el resto de la cola**, por decision explicita.

### Anadido
- **`set_raster_symbology`**: simbologia de raster, clasificada (2-32 clases) o estirada,
  con rampa de color. Era el hueco mas pegado a los flujos reales, donde casi todo el
  producto es raster (NDVI, FCC, P95, pendientes) y NO habia ninguna via: la graduada
  exige capas de entidades y `execute_arcpy` opera sobre una copia, asi que descarta los
  cambios de renderer. Calcula solo las estadisticas de banda si faltan, que es la causa
  numero uno del `E_FAIL` mudo de COM al clasificar.
- **`set_unique_values_symbology`**: simbologia categorica por valores unicos. La paleta
  por defecto reparte tonos por el circulo cromatico (en categorico hace falta DISTINGUIR,
  no ordenar) y es reproducible, para que reexportar una serie de planos no cambie los
  colores. Tope de 100 categorias, NULL omitidos.
- **`describe_mxd`**: version declarada de un `.mxd` **sin abrirlo**, leyendo el stream
  `Version` del compound document. Milisegundos, sin arcpy, sin puente y sin licencia, o
  sea que funciona sobre documentos que ArcMap se niega a abrir. Su veredicto sirve tanto
  para acusar ("se declara mas nuevo que tu ArcMap") como para DESCARTAR ("misma version,
  la causa es otra").
- **`audit_folder`**: inventario de todos los `.mxd` de una carpeta con version, capas,
  fuentes rotas y definition queries. No necesita ArcMap ni el puente. Abre cada documento
  en un **proceso aparte con timeout**, asi que uno colgado no arrastra a los demas ni al
  sistema. Anuncia siempre lo que trunca.
- **Marcadores espaciales**: `get_bookmarks`, `add_bookmark`, `remove_bookmark`,
  `goto_bookmark`. Un nombre repetido reemplaza en vez de duplicar.
- **Suite de tests automaticos** (`tests/test_client_protocol.py`) que corre **sin ArcMap**,
  con un puente falso en un socket local. Cubre defectos que ya ocurrieron: respuesta
  troceada a mitad de caracter multibyte, payload de 400 KB, cierre sin datos, respuesta
  no-JSON, y el invariante de que ninguna tool hable al socket por su cuenta.
- **Guia rapida "tu primer plano en 5 pasos"** en el README.

### Cambiado
- **`ping` deja de pasar por el candado del puente.** Si ArcMap esta ocupado responde igual,
  sin tocar el hilo STA, con `estado`, `comando_en_curso` y `ocupado_desde_s`. Un chequeo de
  salud que solo contesta cuando todo va bien no sirve para nada. El resto de comandos
  siguen dando `busy`, pero ahora dicen QUE comando y cuantos segundos.
- **Puente caido y puente ocupado se nombran con todas las letras** (campo `estado`:
  `puente_caido` / `puente_ocupado`) en las tools que pasan por el cliente. Antes los dos
  estados eran indistinguibles desde fuera y llevaban a relanzar geoprocesos que seguian vivos.
- **`execute_arcpy` avisa cuando el codigo toca simbologia** (`aviso_simbologia`) y redirige
  a la herramienta que si muta la sesion viva. El limite estaba documentado y la herramienta
  no lo mencionaba al devolver un resultado que no habia surtido efecto.
- **El coste de `execute_arcpy` deja de tener una cifra unica.** Lo que domina no es el
  tamano del `.mxd` sino si sus capas apuntan a datos alcanzables: con las fuentes vivas son
  segundos; con una fuente muerta puede no terminar nunca. Los 324,5 s que figuraban como
  coste normal eran ese segundo caso.
- **El README explicaba mal la instancia unica**: culpaba al bloqueo de la DLL cuando lo que
  manda es el puerto, que agarra el primer ArcMap donde se pulse *Iniciar*.
- `tests/test_bridge.py` pasa a llamarse **`tests/sonda_puente.py`**: nunca fue una suite de
  tests sino una sonda manual, y `unittest discover` la ejecutaba al importarla, tumbando la
  suite entera en cualquier maquina sin ArcMap.

### Arreglado
- **Fuga de sockets en el cliente**: al fallar `connect()`, el socket no se cerraba porque el
  `finally` colgaba del otro `try`. Con el puente caido se reintenta en bucle, asi que los
  descriptores se acumulaban. Lo destapo un `ResourceWarning` de la suite nueva, que ahora
  corre con `-W error::ResourceWarning`.
- **Techo de seguridad para los handlers de fondo** (45 min). No compite con sus timeouts
  internos, que suman 40 min en el peor caso legitimo; salta solo si el handler NO VUELVE.
  Sin el, un handler colgado dejaba el puente inservible: ArcMap vivo, sin ventana y sujetando
  el puerto, recuperable solo matandolo por PID.

## [2.8.3] - 2026-08-25

Actualizar deja de ser un misterio.

### Anadido
- **`ACTUALIZAR.bat`** en la raiz, espejo de `INSTALAR.bat`: con ArcMap cerrado, un doble
  clic baja los cambios (`git pull`) y reinstala las dos piezas. Detecta si la carpeta no
  es un repositorio git (caso de quien bajo el ZIP) y explica que hacer en vez de fallar
  con un error de git, y aborta sin reinstalar nada si el `git pull` no sale limpio.
- **`LEEME.txt` en la raiz**, en texto plano y sin acentos a proposito: quien extrae el ZIP
  y hace doble clic en `README.md` se encuentra markdown en crudo o el dialogo de "como
  quieres abrir este archivo"; un `.txt` lo abre el Bloc de notas sin preguntar. Contiene
  solo las dos recetas, los cuatro problemas frecuentes y a donde escribir. Deliberadamente
  minimo: sin numeros de version ni detalle por cliente, para que no se desincronice.
- **Seccion `4. Actualizar` en el `README`**, con la tabla git / ZIP y el aviso de la barra.
- **Seccion `## Actualizar` en `docs/INSTALL.md`**, que no existia: toda la guia estaba
  escrita como *una vez*, y la unica pista de como actualizar era un inciso a media
  pagina. Cubre la receta, por que el servidor Python se actualiza solo con el `git pull`
  y el add-in .NET no, que hacer sin git, y como forzar la comprobacion de version.

### Cambiado
- **El aviso de version nueva dice que hacer y lleva a las instrucciones**, en vez de
  abrir la portada del repositorio y dejar al usuario adivinando que el paquete vive en
  `addin/dist/`. Ahora nombra `ACTUALIZAR.bat`, avisa de que hay que cerrar ArcMap y
  explica por que no puede instalarse solo: mientras ArcMap esta abierto mantiene cargada
  la DLL del add-in. El badge de *Acerca de* apunta al mismo sitio.

  Salio del primer uso real del aviso, el 2026-08-25: funciono, pero dejaba al usuario a
  medio camino.

## [2.8.2] — 2026-08-25

La barra deja de imponerse en cada arranque.

### Corregido
- **La barra `arcmap-mcp` ya no se muestra sola en cada sesión** (`showInitially="false"`
  en el `<Toolbar>` de `Config.xml`). Con `showInitially="true"`, ArcMap forzaba la barra
  visible en **todos** los arranques y recolocaba el resto de barras de herramientas en
  bucle: el layout se descolocaba solo, sesión tras sesión, sin causa aparente. El
  diagnóstico costó una sesión entera porque el síntoma (barras que se mueven) no apunta
  a un add-in, y porque `Normal.mxt` solo se escribe al salir limpio de ArcMap, así que
  la corrección manual del layout se perdía en cada cierre anómalo.

  **Al actualizar, la barra no aparecerá tras instalar.** Actívala una vez en
  *Customize ▸ Toolbars ▸ arcmap-mcp* y ArcMap recordará su sitio.

## [2.8.1] — 2026-07-29

El runner dice en qué fase está, `execute_arcpy` falla con motivo, y la extensión deja
de pelearse consigo misma.

### Añadido
- **Traza de fase del runner.** Desde el add-in, un runner atascado abriendo un
  documento y uno reclasificando un ráster de 4 GB son el mismo `python.exe` que no
  termina: el reloj de pared no distingue colgado de trabajando. Ahora el runner anota
  su fase (`importando arcpy`, `leyendo job`, `abriendo documento` con el tamaño del
  mxd, `ejecutando codigo`, `serializando salida`, `terminado`) en un fichero al lado
  del `out`, y el add-in lo sondea cada segundo: cada cambio de fase queda en el log con
  su marca de tiempo. Si salta el timeout, el error ya no es un «timeout» mudo sino
  «atascado en la fase 'abriendo documento (5,9 MB)' desde hace 412 s», y el `job_*.json`
  y la traza se conservan como evidencia. La escritura de la fase no puede romper el job:
  falla en silencio si falla.

### Corregido
- **`execute_arcpy` podía tardar media hora en dar señales de vida.** El tope del
  subproceso arcpy era de 1800 s para *todas* las operaciones del runner, incluida
  `execute_code`, que es interactiva: el cliente MCP se rinde a los 120 s, así que el
  fallo no llegaba nunca en forma de error sino de cuelgue mudo, y dejaba un
  `python.exe` huérfano vivo que además impedía cerrar ArcMap. Ahora `execute_code`
  tiene su propio tope (**`ARCMAP_EXEC_TIMEOUT`, 900 s** por defecto) y el resto de
  operaciones del runner (DDP, hidrología, índices, que sí son legítimamente largas)
  conserva el amplio (`ARCMAP_SUBPROCESS_TIMEOUT`, 1800 s). Al agotarse, el subproceso
  se mata, se conserva el `job_*.json` como evidencia y el error dice en qué fase se
  quedó y qué hacer. Del lado del servidor MCP, `execute_arcpy` deja de usar `GP_TIMEOUT`
  y espera 930 s, deliberadamente **por encima** del tope del add-in, para que gane el
  error con fase en vez de un corte de socket que dejaría el runner huérfano vivo.
  El tope es una red de seguridad contra runners eternos, no un presupuesto de
  rendimiento: 900 s y no 300 porque abrir el mxd de 5,9 MB medido costó 324 s, y un
  tope de 300 mataría un `usar_documento=true` legítimo.
- **La extensión se cargaba 3-4 veces por arranque y todas menos la primera decían que
  el puente no había arrancado.** El servidor vivía en un campo de *instancia*: las
  cargas 2..N veían su propio `_server` a null, intentaban bindear el 27179 y morían con
  `SocketException`, dejando un «Autoarranque activo pero el puente no arrancó» que era
  falso — la primera carga lo había levantado bien. El puente es un recurso del proceso,
  así que su estado pasa a estático, con guard de instancia única en `OnStartup` y
  propiedad explícita: solo la carga que lo arrancó lo para en su `OnShutdown`, para que
  descargar una instancia espuria no tumbe el puente bueno. La comprobación de versión
  en GitHub también corre una sola vez por proceso, y no cuatro.

### Notas técnicas
- Medición del 2026-07-29 sobre un mxd de 5,9 MB: el mismo `RESULT = 2 + 2` tarda
  **6,4 s sin documento y 324,5 s con él** (51x). Abrir el documento es todo el coste;
  el código ejecutado no pinta nada. De ahí que el mensaje de timeout empuje a
  `usar_documento=false`.

## [2.8.0] — 2026-07-24

Aviso de nuevas versiones y reporte de problemas desde la barra.

### Añadido
- **Aviso de nueva versión.** Al abrir ArcMap, el add-in comprueba en segundo plano
  (como mucho una vez al día, sin bloquear el arranque) si hay una versión más reciente
  publicada como tag en GitHub. Si la hay, muestra un aviso **una sola vez** por versión
  y ofrece abrir el repositorio. El estado («al día» / «hay vX disponible») queda visible
  en el botón **Estado** y en **Acerca de**. Sin internet o con límite de la API de
  GitHub, no pasa nada: es silencioso y tolerante a fallo. La comprobación se cachea en
  `HKCU\Software\pedralcg\arcmap-mcp`.
- **Botón «Reportar».** Abre un formulario con el diagnóstico de la sesión
  (versiones, entorno, contadores) ya preparado, y permite reportar por **issue de
  GitHub** o por **email**, ambos pre-rellenados. El diagnóstico es **no sensible**: no
  incluye nombres de capas, título del documento ni rutas. El **log** (que sí puede
  contener datos de proyecto) nunca se adjunta solo: se prepara aparte en el Escritorio,
  con un aviso para revisarlo antes de compartirlo.

### Notas técnicas
- La comprobación de versión fuerza **TLS 1.2** (`ServicePointManager.SecurityProtocol`):
  .NET Framework 4.5 no lo habilita por defecto y la API de GitHub lo exige. La petición
  envía `User-Agent` (obligatorio para la API) y usa un timeout corto.

## [2.7.0] — 2026-07-23

Simbología graduada nativa sobre la capa viva.

### Añadido
- **`set_graduated_symbology`**: aplica colores graduados (class breaks) a una capa
  de la sesión por un campo numérico, in-process y persistente (se guarda con
  `save_mxd`). Cubre el hueco entre las dos vías que había: `execute_arcpy` no puede
  cambiar el renderer de la sesión —opera sobre una copia del documento y lo
  descarta— y `apply_symbology_from_layer` exige un `.lyr` plantilla. Ahora se
  construye el `IClassBreaksRenderer` directamente. Parámetros: `campo`, `num_clases`
  (2-32, defecto 5), `metodo` (natural_breaks | quantile | equal_interval |
  geometrical_interval | standard_deviation), `color_desde`/`color_hasta` (RGB) y
  `tamano`. Símbolo según geometría (línea, relleno o marcador). El histograma se
  calcula sobre todos los valores del campo en la fuente (no honra definition query
  ni selección; para un subconjunto, fíjalo con una definition query permanente).

## [2.6.1] — 2026-07-23

Arreglo del autoarranque, que no llegaba a guardarse.

### Corregido
- **La casilla «Autoarranque» revertía a «No» sola, ~2 s después de ponerla en «Sí».**
  El `MessageBox` de confirmación se mostraba *dentro* de `OnSelChange` del ComboBox; al
  cerrarse un diálogo modal, ArcMap revierte la selección del combo al primer ítem y
  vuelve a disparar `OnSelChange` (esta vez con «No»), que reescribía la preferencia
  recién guardada. La escritura al registro nunca falló —el log mostraba «guardado como
  SI (relectura: SI)» e inmediatamente «guardado como NO (relectura: NO)»—: el problema
  era ese re-disparo espurio. Ahora el aviso se pospone al *message pump*
  (`StaDispatcher.Post`, prioridad Background) para que corra cuando el combo ya ha
  consolidado su selección, y el guard `_sincronizando` ignora cualquier re-disparo que
  llegue entretanto.

## [2.6.0] — 2026-07-22

`execute_arcpy` deja de copiar el documento cuando no hace falta. En sesiones
grandes esa copia bloqueaba ArcMap durante minutos y el puente parecía caído.

### Cambiado
- **`execute_arcpy` solo copia el documento si el código lo usa.** Antes hacía un
  `SaveAsDocument` del mxd en el hilo de ArcMap *siempre*; con decenas de capas y
  ortofotos eso tarda minutos, deja la interfaz sin responder y hace que cualquier
  petición posterior (incluido `ping`) parezca un puente muerto — cuando el código
  típico (geoprocesar un ráster, recorrer una tabla) no toca el documento para nada.
  Ahora se decide leyendo si el código menciona `mxd`, `df` o `mapping`, y el nuevo
  parámetro **`usar_documento`** fuerza la decisión en cualquiera de los dos sentidos.
  Sin documento, `mxd` y `df` no existen dentro del código.
- **La copia del documento ya no se serializa desde ArcMap: se copia el `.mxd` del
  disco.** `SaveAsDocument` era la única parte de `execute_arcpy` que corría *dentro*
  del proceso de ArcMap, y serializar un documento con capas pesadas o fuentes rotas
  podía **tumbar ArcMap entero** (visto en un proyecto de 84 capas con ortofotos ECW).
  Copiar un fichero no puede hacer eso, y además es instantáneo. La contrapartida —los
  cambios sin guardar de la sesión no se reflejan— se avisa en la respuesta, y
  `serializar_sesion=True` recupera el comportamiento anterior cuando se necesite.
- El tiempo máximo para serializar el documento sube de 60 s a 600 s: en sesiones
  pesadas, 60 s se agotaban antes de terminar una copia legítima.

### Añadido
- El log registra el inicio, la duración y el tamaño de cada copia del documento, y
  la preferencia de autoarranque que se lee al arrancar y la que se guarda al
  cambiarla (con relectura de comprobación).

## [2.5.0] — 2026-07-22

Instalación de un solo comando, autoarranque opcional del puente y el arreglo de un
fallo que dejaba `execute_arcpy` inservible en la mitad de las llamadas.

### Añadido
- **`install.ps1`**: instalador end-to-end e idempotente. Detecta la versión de ArcMap
  y el Python 2.7 de ArcGIS, prepara el entorno del servidor, instala el add-in en la
  ruta que ArcMap lee de verdad y registra el servidor en los clientes indicados
  (`-Clientes todos`) respetando el resto de su configuración. Incluye
  `-SoloVerificar` (diagnóstico con ping real al puente) y `-Desinstalar`.
- **Casilla «Autoarranque»** en la barra del add-in: con ella marcada, el puente se
  levanta solo al abrir ArcMap. La preferencia se guarda por usuario en el registro
  (`HKCU\Software\pedralcg\arcmap-mcp`), así que sobrevive a las actualizaciones.

### Corregido
- **`execute_arcpy` fallaba con `Error reading JObject … line 0, position 0`** siempre
  que el resultado era ASCII puro. En Python 2, `json.dumps(ensure_ascii=False)`
  devuelve `str` cuando no hay ningún carácter no-ASCII, y escribir ese `str` en un
  fichero abierto con codificación explícita lanza `TypeError` **después** de haber
  truncado el fichero de salida: el add-in recibía cero bytes. Bastaba una tilde en la
  respuesta para que la misma llamada funcionara, de ahí que el fallo pareciera
  aleatorio. Ahora la salida se serializa entera antes de abrir el fichero, se escribe
  de forma atómica y se coacciona a texto Unicode de forma explícita.
- Salida ilegible o vacía del proceso arcpy: el add-in devuelve un error accionable
  (código de salida, `stderr` y primeros bytes) en vez de propagar la excepción del
  parser, y **conserva** los ficheros del trabajo fallido para poder diagnosticarlo.
- **`start-arcmap-mcp.ps1` no funcionaba con la PowerShell que trae Windows**: usaba el
  operador `??`, que solo existe en PowerShell 7. Ahora es compatible con la 5.1.
- Los scripts se distribuyen como UTF-8 **con BOM** y sin tipografía fuera de ASCII:
  Windows PowerShell 5.1 lee los ficheros sin BOM como cp1252, y ahí un guion largo se
  descompone en caracteres entre los que aparece una comilla tipográfica, que PowerShell
  acepta como delimitador de cadena y rompe el script entero. `empaquetar.ps1` verifica
  ahora que todos los scripts parseen con la 5.1 antes de generar el paquete.
- Los flujos de salida y de error del proceso arcpy se leen ambos en asíncrono: con
  más de unos pocos kilobytes de mensajes, la tubería se llenaba y el proceso quedaba
  colgado hasta agotar el tiempo de espera.

## [2.4.3] — 2026-06-11

El puente dentro de ArcMap se reescribe como **add-in .NET (C#/ArcObjects)**,
sustituyendo al puente Python 2.7 embebido de la 1.x. El servidor MCP, el protocolo,
los nombres de las herramientas y la configuración de los clientes **no cambian**:
quien ya tenía el server registrado solo necesita instalar el add-in.

**Por qué.** La 1.x validó el concepto, pero ejecutar un runtime Python embebido
dentro del proceso de ArcMap resultó ser fuente de corrupción de heap
(crashes `0xc0000374` al cerrar, `Normal.mxt` corrupto). El add-in .NET usa la vía
de extensión soportada por la plataforma: COM gestionado por el CLR, sin intérprete
embebido. El código arcpy que sigue haciendo falta (código arbitrario, Data Driven
Pages, análisis ambiental) corre ahora **fuera de proceso**, sobre un snapshot del
documento.

### Añadido
- `export_jpg`: exporta el layout a JPG (48 herramientas en total).
- Cancelación con **ESC** de render y exports (`ITrackCancel`).
- Las herramientas arcpy (execute_arcpy, DDP, ambientales) ya **no congelan la
  interfaz** de ArcMap: corren en un proceso aparte.
- Log de diagnóstico del add-in en `C:\MCP_Logs\arcmap-mcp.log`.
- Instalación de un clic del puente: `addin\dist\arcmap-mcp.esriaddin`.

### Cambiado
- Puente reimplementado en .NET nativo (ArcObjects vía CLR); mismo protocolo, mismo
  puerto (27179), mismos contratos JSON.
- `execute_arcpy` y las herramientas de Data Driven Pages operan sobre un **snapshot**
  del documento: leen el estado real de la sesión, pero sus cambios al .mxd no
  repercuten en la sesión viva (las salidas a disco sí; detalle en `docs/TOOLS.md`).
- `goto_ddp_page` pasa a ser un encuadre aproximado a la página (el atlas vivo no se
  pagina desde fuera de arcpy).
- `calculate_geometry` corre nativa en el proceso de ArcMap (evita el bloqueo de
  esquema sobre fuentes cargadas en la TOC y honra definition query y selección).
- Las herramientas que mutan el mapa notifican el cambio a la vista: las leyendas
  configuradas con "only show classes that are visible" se actualizan también en
  exports automatizados.
- El add-in escucha solo en `127.0.0.1`; el acceso remoto se documenta vía túnel
  cifrado.

### Retirado
- El puente Python embebido (`arcmap_bridge.py`) y su add-in de botonera: el add-in
  .NET cubre ambos papeles. Quedan disponibles en el historial del repositorio
  (tag `v1.0.0`).
- Variables de entorno del puente retirado: `ARCMAP_BRIDGE_BIND`, `ARCMAP_MCP_DIR`.

## [1.0.0] — 2026-06-03

Primera versión pública: puente Python 2.7 embebido en ArcMap (socket + sondeo en el
hilo principal) + servidor MCP externo (Python 3 + FastMCP). 47 herramientas probadas
end-to-end sobre ArcMap 10.5, registrables en 5 clientes IA (Claude Code, Claude
Desktop, Gemini CLI, Antigravity, OpenCode).
