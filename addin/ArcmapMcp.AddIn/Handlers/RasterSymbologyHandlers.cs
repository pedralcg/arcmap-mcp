using System;
using System.Globalization;
using System.Linq;
using ESRI.ArcGIS.ArcMapUI;
using ESRI.ArcGIS.Carto;
using ESRI.ArcGIS.DataSourcesRaster;
using ESRI.ArcGIS.Display;
using ESRI.ArcGIS.Geodatabase;
using Newtonsoft.Json.Linq;

namespace ArcmapMcp.AddIn.Handlers
{
    /// <summary>
    /// Simbología de RÁSTER: clasificada y estirada.
    ///
    /// Por qué existe este fichero aparte: `set_graduated_symbology` exige un
    /// IGeoFeatureLayer (LayerHandlers.cs), así que hasta 2026-08-27 NO había
    /// forma de simbolizar un ráster desde el MCP. `execute_arcpy` tampoco valía:
    /// opera sobre una copia del documento y los cambios al renderer se descartan
    /// por diseño (ADR-004). Era el hueco más pegado a los flujos forestales reales,
    /// donde casi todo el producto es ráster: NDVI, FCC, P95, pendientes.
    ///
    /// La familia de interfaces es OTRA que en vectorial: aquí manda
    /// IRasterRenderer (+ IRasterClassifyColorRampRenderer o
    /// IRasterStretchColorRampRenderer), no IFeatureRenderer, y el orden de las
    /// llamadas importa — ver el comentario de Update() más abajo.
    /// </summary>
    internal static class RasterSymbologyHandlers
    {
        /// <summary>
        /// set_raster_symbology: aplica simbología a una capa ráster de la TOC.
        ///
        /// modo="clasificado" (por defecto): N clases con rampa de color.
        /// modo="estirado": rampa continua entre el mínimo y el máximo.
        /// </summary>
        public static JObject SetRasterSymbology(JObject parameters)
        {
            string capa = (string)parameters["capa"];
            if (string.IsNullOrEmpty(capa))
                throw new ArgumentException("Indica 'capa' (nombre del ráster en la TOC).");

            string modo = ((string)parameters["modo"] ?? "clasificado").ToLowerInvariant();
            if (modo == "classified") modo = "clasificado";
            if (modo == "stretched") modo = "estirado";
            if (modo == "unique" || modo == "unique_values" || modo == "unicos") modo = "unico";
            if (modo != "clasificado" && modo != "estirado" && modo != "unico" && modo != "rgb")
                throw new ArgumentException("'modo' debe ser 'clasificado', 'estirado', 'unico' o 'rgb' "
                    + "(alias: classified / stretched / unique). Recibido: " + modo);

            Documento doc;
            IMap map = MapHandlers.FocusMap(out doc);
            ILayer capaEncontrada = MapHandlers.FindLayer(map, capa);
            IRasterLayer rl = capaEncontrada as IRasterLayer;
            if (rl == null)
            {
                // Mensaje que REDIRIGE en vez de solo negar: el error mudo es lo que
                // costó una sesión entera de trabajo real.
                string queEs = capaEncontrada == null
                    ? "no existe ninguna capa con ese nombre en la TOC"
                    : (capaEncontrada is IGeoFeatureLayer
                        ? "es una capa de ENTIDADES; para eso usa set_graduated_symbology "
                          + "(rangos) o set_unique_values_symbology (categorías)"
                        : "no es una capa ráster");
                throw new ArgumentException("'" + capa + "': " + queEs + ".");
            }

            IRaster raster = rl.Raster;
            if (raster == null)
                throw new ArgumentException("La capa ráster '" + capa
                    + "' no tiene datos accesibles (¿fuente rota?). Revisa con list_broken_data_sources.");

            IColor desde = Parametros.LeerColor(parameters["color_desde"], "color_desde", 255, 255, 178);
            IColor hasta = Parametros.LeerColor(parameters["color_hasta"], "color_hasta", 189, 0, 38);

            // La opacidad de un ráster temático no es decoración: es lo que deja
            // ver la ortofoto debajo, y en QGIS viaja con el estilo. Aquí es un
            // parámetro de cualquier modo, no solo del de valores únicos.
            //
            // Se valida ANTES de tocar el renderer, y ese orden es el arreglo del
            // bug de la v2.4.3: con la validación al final, un valor fuera de rango
            // dejaba el renderer ya cambiado, devolvía error y NO llegaba a
            // ContentsChanged, así que la leyenda exportaba el estado viejo sobre un
            // mapa ya repintado. Un parámetro inválido no debe dejar la sesión a
            // medio aplicar.
            int? transparencia = null;
            JToken transp = parameters["transparencia"];
            if (transp != null && transp.Type != JTokenType.Null)
            {
                transparencia = Parametros.LeerEntero(transp, "transparencia", 0, 0, 100);
                ILayerEffects efectosPrevios = rl as ILayerEffects;
                if (efectosPrevios == null || !efectosPrevios.SupportsTransparency)
                    throw new ArgumentException("La capa '" + capa + "' no admite transparencia.");
            }

            JObject detalle;
            if (modo == "clasificado")
                detalle = AplicarClasificado(rl, raster, parameters, desde, hasta);
            else if (modo == "unico")
                detalle = AplicarValoresUnicos(rl, raster, parameters);
            else if (modo == "rgb")
                detalle = AplicarRgb(rl, raster, parameters);
            else
                detalle = AplicarEstirado(rl, raster, desde, hasta, LeerAlgoritmo(parameters["algoritmo"]));

            if (transparencia.HasValue)
            {
                ((ILayerEffects)rl).Transparency = (short)transparencia.Value;
                detalle["transparencia"] = transparencia.Value;
            }

            MapHandlers.NotificarCambioContenido(map, doc);

            detalle["capa"] = rl.Name;
            detalle["modo"] = modo;
            return Protocol.Result(detalle);
        }

        /// <summary>
        /// Composición RGB de un ráster multibanda. Una ortofoto PNOA de 4 bandas (ECW)
        /// añadida desde fuera entraba con UNA banda estirada, en azul, y la salida era
        /// copiar un .lyr de otro plano (serie real, 2026-10-06).
        ///
        /// En 8 bits no se estira: una ortofoto ya viene con su rango de 0 a 255, y así
        /// no hace falta calcular estadísticas (que se escriben junto a la fuente). Con
        /// más bits se deja el estiramiento por defecto del renderer.
        /// </summary>
        private static JObject AplicarRgb(IRasterLayer rl, IRaster raster, JObject parameters)
        {
            // 🔴 El ráster de la capa NO sirve para contar bandas: tras una simbología de una
            // banda (clasificado, estirado), rl.Raster devuelve SOLO esa banda, y un fichero de
            // 3 bandas decía tener 1 (lo cazó la regresión, 2026-10-06). Se usa el ráster
            // completo del dataset.
            IRasterDataset ds = ((IRaster2)raster).RasterDataset;
            raster = ((IRasterDataset2)ds).CreateFullRaster();
            int nBandas = ((IRasterBandCollection)raster).Count;
            int[] bandas = { 1, 2, 3 };
            JArray tBandas = parameters["bandas"] as JArray;
            if (Parametros.Dado(parameters["bandas"]))
            {
                if (tBandas == null || tBandas.Count != 3)
                    throw new ArgumentException("'bandas' son tres números, rojo, verde y azul, contando desde 1: [1, 2, 3].");
                bandas = tBandas.Select(t => (int)t).ToArray();
            }
            foreach (int b in bandas)
                if (b < 1 || b > nBandas)
                    throw new ArgumentException("El ráster tiene " + nBandas + " banda(s); la " + b + " no existe."
                        + (nBandas < 3 ? " Con menos de 3 bandas no hay composición RGB: usa 'estirado'." : ""));

            IRasterRGBRenderer rgb = new RasterRGBRendererClass();
            IRasterRenderer render = (IRasterRenderer)rgb;
            render.Raster = raster;
            rgb.RedBandIndex = bandas[0] - 1;
            rgb.GreenBandIndex = bandas[1] - 1;
            rgb.BlueBandIndex = bandas[2] - 1;
            bool ochoBits = ((IRasterProps)raster).PixelType == rstPixelType.PT_UCHAR;
            if (ochoBits)
                ((IRasterStretch)rgb).StretchType = esriRasterStretchTypesEnum.esriRasterStretch_NONE;
            render.Update();
            rl.Renderer = render;

            IRasterRGBRenderer leido = (IRasterRGBRenderer)rl.Renderer;
            return new JObject
            {
                ["bandas"] = new JArray(leido.RedBandIndex + 1, leido.GreenBandIndex + 1, leido.BlueBandIndex + 1),
                ["num_bandas"] = nBandas,
                ["estiramiento"] = ((IRasterStretch)leido).StretchType.ToString().Replace("esriRasterStretch_", "")
            };
        }

        private static JObject AplicarClasificado(IRasterLayer rl, IRaster raster,
            JObject parameters, IColor desde, IColor hasta)
        {
            // Cortes fijos: los límites superiores de cada clase. El inferior de la primera es
            // el mínimo del ráster, que lo pone el propio renderer (get_Break(0)).
            double[] cortesFijos = LayerHandlers.LeerCortes(parameters["cortes"]);
            if (cortesFijos != null && Parametros.Dado(parameters["num_clases"]))
                throw new ArgumentException("Con 'cortes' sobra 'num_clases': las clases son las que dan los cortes.");
            int numClases = cortesFijos != null ? cortesFijos.Length
                : Parametros.LeerEntero(parameters["num_clases"], "num_clases", 5, 2, 32);

            // conservar_colores: los colores de la clasificación que la capa YA tiene, para
            // cambiar solo los cortes (op `breaks` de una serie de montes, 212 veces: los planos traían su
            // paleta y lo que cambiaba eran los límites). Se leen ANTES de sustituir el renderer.
            bool conservar = Parametros.LeerBool(parameters["conservar_colores"], "conservar_colores", false);
            IColor[] coloresActuales = null;
            if (conservar)
            {
                if (Parametros.Dado(parameters["colores"]) || Parametros.Dado(parameters["color_desde"])
                    || Parametros.Dado(parameters["color_hasta"]))
                    throw new ArgumentException("'conservar_colores' y 'colores'/'color_desde'/'color_hasta' se excluyen.");
                IRasterClassifyColorRampRenderer actual = rl.Renderer as IRasterClassifyColorRampRenderer;
                if (actual == null)
                    throw new ArgumentException("'conservar_colores' necesita que la capa ya esté clasificada (ahora es "
                        + (rl.Renderer == null ? "sin simbología" : rl.Renderer.GetType().Name) + ").");
                coloresActuales = new IColor[actual.ClassCount];
                for (int i = 0; i < actual.ClassCount; i++)
                {
                    IFillSymbol fs = actual.get_Symbol(i) as IFillSymbol;
                    if (fs == null || fs.Color == null)
                        throw new ArgumentException("La clase " + (i + 1) + " no tiene un color de relleno que conservar.");
                    coloresActuales[i] = (IColor)((ESRI.ArcGIS.esriSystem.IClone)fs.Color).Clone();
                }
                if (cortesFijos != null && cortesFijos.Length != coloresActuales.Length)
                    throw new ArgumentException("La capa tiene " + coloresActuales.Length + " clases y 'cortes' trae "
                        + cortesFijos.Length + ": para conservar los colores hacen falta tantos cortes como clases. Pasa"
                        + " 'colores' si cambias el número de clases.");
                if (cortesFijos == null && !Parametros.Dado(parameters["num_clases"]))
                    numClases = coloresActuales.Length;
            }

            // Sin estadísticas no hay clasificación posible: el renderer necesita
            // saber mínimo, máximo e histograma. Muchos .tif llegan sin ellas (los
            // que salen de un geoproceso, típicamente), y el síntoma es un E_FAIL
            // mudo desde COM. Se calculan aquí en vez de mandar al usuario a
            // hacerlo a mano, que es lo que hacía la primera versión de esto.
            JObject estadisticas = AsegurarEstadisticas(raster);

            IRasterClassifyColorRampRenderer clasificado = new RasterClassifyColorRampRendererClass();
            IRasterRenderer render = (IRasterRenderer)clasificado;

            // ORDEN OBLIGATORIO, y es la trampa de esta API: Raster → Update() →
            // ClassCount → Update(). El PRIMER Update() es el que hace que el
            // renderer lea el ráster y construya una clasificación por defecto; si
            // se pone ClassCount antes de eso, no hay nada sobre lo que reclasificar
            // y Update() revienta con E_FAIL.
            render.Raster = raster;
            try
            {
                render.Update();
                clasificado.ClassCount = numClases;
                render.Update();
            }
            catch (Exception ex)
            {
                throw new ArgumentException("No se pudo clasificar el ráster en " + numClases
                    + " clases: " + ex.Message
                    + ". Comprueba que la banda tiene valores variados y estadísticas válidas; "
                    + "un ráster constante o todo NoData no se puede clasificar.");
            }

            int nReal = clasificado.ClassCount;
            if (cortesFijos != null)
            {
                if (nReal != cortesFijos.Length)
                    throw new ArgumentException("El ráster no admite " + cortesFijos.Length + " clases (salen " + nReal
                        + "): ¿tiene menos valores distintos que cortes?");
                for (int k = 0; k < nReal; k++)
                    clasificado.set_Break(k + 1, cortesFijos[k]);
            }

            // Los colores salen de una de dos vías, y la explícita manda: o los N
            // colores que da quien llama, o una rampa entre los dos extremos. Los
            // explícitos son la ÚNICA vía fiable cuando las clases son categóricas
            // o los cortes vienen fijados por percentil, porque entonces el color
            // no es un gradiente que se pueda derivar: es una decisión por clase.
            IColor[] paleta;
            if (coloresActuales != null)
            {
                if (coloresActuales.Length != nReal)
                    throw new ArgumentException("La capa tenía " + coloresActuales.Length + " clases y salen " + nReal
                        + ": no se pueden conservar los colores. Pasa 'cortes' (uno por clase) o 'colores'.");
                paleta = coloresActuales;
            }
            else
            {
                paleta = LeerPaleta(parameters["colores"], nReal);
                if (paleta == null)
                    paleta = ConstruirRampa(desde, hasta, nReal, LeerAlgoritmo(parameters["algoritmo"]));
            }

            string[] etiquetas;
            JToken tEtiquetas = parameters["etiquetas"];
            if (tEtiquetas != null && tEtiquetas.Type == JTokenType.String)
            {
                // "auto": a partir de los cortes, igual que set_graduated_symbology.
                var limites = new double[nReal + 1];
                for (int k = 0; k <= nReal; k++)
                    limites[k] = clasificado.get_Break(k);
                etiquetas = LayerHandlers.LeerEtiquetasDeClases(tEtiquetas, limites);
            }
            else
                etiquetas = LeerEtiquetas(tEtiquetas, nReal);

            for (int i = 0; i < nReal; i++)
            {
                ISimpleFillSymbol relleno = new SimpleFillSymbolClass
                {
                    Color = paleta[i],
                    Style = esriSimpleFillStyle.esriSFSSolid
                };
                // Sin borde: en un ráster el contorno de cada clase es ruido visual.
                ISimpleLineSymbol sinBorde = new SimpleLineSymbolClass
                {
                    Style = esriSimpleLineStyle.esriSLSNull
                };
                relleno.Outline = sinBorde;

                clasificado.set_Symbol(i, (ISymbol)relleno);

                // OJO con la indexación de get_Break, que costó un diagnóstico:
                // el array tiene ClassCount+1 valores y el 0 es el MÍNIMO del
                // ráster, no el techo de la primera clase. El techo de la clase i
                // es get_Break(i+1). Leer 0..n-1 (lo que hacía esto hasta el
                // 2026-09-04) usaba el mínimo como techo de la clase 0 y nunca
                // llegaba a leer el techo de la última: sobre un ráster de enteros
                // 1..5 con 5 clases devolvía [1,1,2,3,4] en vez de [1,2,3,4,5], y
                // la leyenda salía rotulada con el corte duplicado.
                double inf = clasificado.get_Break(i);
                double sup = clasificado.get_Break(i + 1);
                clasificado.set_Label(i, etiquetas != null
                    ? etiquetas[i]
                    : Etiqueta(inf) + " – " + Etiqueta(sup));
            }

            // Segundo Update(): consolida símbolos y etiquetas en la leyenda.
            render.Update();
            // El anterior se guarda: si ArcMap no respeta los cortes se devuelve, para que el
            // error no deje la capa reclasificada en vivo (revisión del 2026-10-25).
            IRasterRenderer anterior = rl.Renderer;
            rl.Renderer = render;

            // Leídos de vuelta del renderer de la capa, después del Update: si este
            // reclasificara, los cortes pedidos no serían los dibujados.
            var leido = (IRasterClassifyColorRampRenderer)rl.Renderer;
            var cortes = new JArray();
            var etiquetasLeidas = new JArray();
            for (int i = 0; i < leido.ClassCount; i++)
            {
                cortes.Add(leido.get_Break(i + 1));
                etiquetasLeidas.Add(leido.get_Label(i));
            }
            if (cortesFijos != null)
                for (int k = 0; k < cortesFijos.Length; k++)
                    if (Math.Abs((double)cortes[k] - cortesFijos[k]) > 1e-9 * Math.Max(1, Math.Abs(cortesFijos[k])))
                    {
                        rl.Renderer = anterior;
                        throw new InvalidOperationException("ArcMap no ha respetado los cortes: pedidos "
                            + string.Join(", ", cortesFijos) + "; dibujados " + string.Join(", ", cortes)
                            + ". La capa se queda con la simbología que tenía.");
                    }

            var colores = new JArray();
            for (int i = 0; i < leido.ClassCount; i++)
            {
                IFillSymbol fs = leido.get_Symbol(i) as IFillSymbol;
                colores.Add(fs != null ? Parametros.Hex(fs.Color) : null);
            }
            var res = new JObject
            {
                ["num_clases"] = leido.ClassCount,
                ["cortes"] = cortes,
                ["etiquetas"] = etiquetasLeidas,
                ["colores"] = colores
            };
            if (coloresActuales != null)
                res["colores_conservados"] = true;
            if (estadisticas != null)
                res["estadisticas_calculadas"] = estadisticas;
            // Como set_graduated_symbology: con cortes fijos, lo que pase del último no se pinta.
            double? maximo = MaximoDeLaBanda(raster);
            if (cortesFijos != null && maximo != null && maximo.Value > cortesFijos[cortesFijos.Length - 1])
                res["aviso"] = "El máximo del ráster (" + Etiqueta(maximo.Value) + ") pasa del último corte ("
                    + Etiqueta(cortesFijos[cortesFijos.Length - 1]) + "): esos píxeles no se dibujan. Añade un"
                    + " corte final mayor o igual que el máximo.";
            return res;
        }

        private static double? MaximoDeLaBanda(IRaster raster)
        {
            try
            {
                IRasterBandCollection bandas = raster as IRasterBandCollection;
                if (bandas == null || bandas.Count == 0)
                    return null;
                IRasterBand banda = bandas.Item(0);
                bool tiene;
                banda.HasStatistics(out tiene);
                return tiene ? (double?)banda.Statistics.Maximum : null;
            }
            catch { return null; }
        }

        /// <summary>Valores de la tabla de atributos del ráster (campo Value), o null si no tiene:
        /// sin tabla no se puede saber qué valores existen sin leer el ráster entero.</summary>
        private static System.Collections.Generic.HashSet<double> ValoresDeLaTabla(IRaster raster)
        {
            try
            {
                IRasterBandCollection bandas = raster as IRasterBandCollection;
                if (bandas == null || bandas.Count == 0)
                    return null;
                IRasterBand banda = bandas.Item(0);
                bool tiene;
                banda.HasTable(out tiene);
                if (!tiene)
                    return null;
                ITable tabla = banda.AttributeTable;
                int i = tabla.FindField("Value");
                if (i < 0)
                    return null;
                var vistos = new System.Collections.Generic.HashSet<double>();
                ICursor cursor = tabla.Search(null, false);
                try
                {
                    IRow fila;
                    while ((fila = cursor.NextRow()) != null)
                        vistos.Add(Convert.ToDouble(fila.get_Value(i), CultureInfo.InvariantCulture));
                }
                finally { System.Runtime.InteropServices.Marshal.ReleaseComObject(cursor); }
                return vistos;
            }
            catch { return null; }
        }

        /// <summary>
        /// Valores únicos: un color por valor de píxel. Es lo que pide un ráster
        /// CATEGÓRICO —una máscara de visibilidad, un FCC binario, cualquier
        /// reclasificación, un `paletted` traído de QGIS—, y hasta 2026-09-11 no
        /// tenía camino: el modo clasificado revienta con un E_FAIL de COM sobre
        /// valores 0/1/2 porque no hay histograma que cortar, y clasificar una
        /// categoría sería mentir sobre el dato de todas formas.
        ///
        /// `transparentes` es la pieza que no se ve venir: en QGIS el paletted
        /// deja SIN PINTAR todo valor que no esté en la paleta, y ahí es donde va
        /// el 0 de "no visible", que suele ser el 90 % del ráster. La traducción
        /// exacta es una clase con el color en NullColor, que no pinta nada y que
        /// ArcMap tampoco saca en la leyenda. Sin ella el ráster tapa el mapa.
        /// </summary>
        private static JObject AplicarValoresUnicos(IRasterLayer rl, IRaster raster, JObject parameters)
        {
            double[] valores = LeerValores(parameters["valores"], "valores");
            if (valores == null || valores.Length == 0)
                throw new ArgumentException("En modo 'unico' hace falta 'valores': la lista de valores de "
                    + "píxel a pintar (ej. [1, 2]). No se deducen del ráster: un ráster grande no tiene "
                    + "por qué tener tabla de atributos, y adivinarlos sería inventar la leyenda.");
            if (valores.Length > 100)
                throw new ArgumentException("'valores' trae " + valores.Length
                    + " entradas; el tope es 100. Por encima de eso no es una leyenda, es un colormap: "
                    + "usa modo 'clasificado' o un .lyr con apply_symbology_from_layer.");

            double[] transparentes = LeerValores(parameters["transparentes"], "transparentes") ?? new double[0];
            IColor[] paleta = LeerPaleta(parameters["colores"], valores.Length)
                ?? PaletaCategorica(valores.Length);
            string[] etiquetas = LeerEtiquetas(parameters["etiquetas"], valores.Length);

            IRasterUniqueValueRenderer uvr = new RasterUniqueValueRendererClass();
            IRasterRenderer render = (IRasterRenderer)uvr;
            render.Raster = raster;

            int total = valores.Length + transparentes.Length;
            uvr.Field = "Value";
            uvr.HeadingCount = 1;
            uvr.set_Heading(0, "Value");
            uvr.set_ClassCount(0, total);

            int clase = 0;
            var pintados = new JArray();
            for (int i = 0; i < valores.Length; i++, clase++)
            {
                uvr.AddValue(0, clase, ValorDePixel(valores[i]));
                uvr.set_Symbol(0, clase, SimboloPlano(paleta[i]));
                uvr.set_Label(0, clase, etiquetas != null ? etiquetas[i] : Etiqueta(valores[i]));
                pintados.Add(valores[i]);
            }
            foreach (double v in transparentes)
            {
                IColor nulo = new RgbColorClass { Red = 255, Green = 255, Blue = 255, NullColor = true };
                uvr.AddValue(0, clase, ValorDePixel(v));
                uvr.set_Symbol(0, clase, SimboloPlano(nulo));
                uvr.set_Label(0, clase, "");   // vacía: ArcMap no la saca en la leyenda
                clase++;
            }

            try
            {
                render.Update();
            }
            catch (Exception ex)
            {
                throw new ArgumentException("No se pudo aplicar la simbología de valores únicos: "
                    + ex.Message + ". Comprueba que los valores existen en el ráster y que son del "
                    + "tipo de píxel correcto (un ráster de enteros no casa con valores decimales).");
            }
            rl.Renderer = render;

            // Leído de vuelta del renderer de la capa (H-11): antes se devolvía lo pedido.
            var leidoUv = rl.Renderer as IRasterUniqueValueRenderer;
            if (leidoUv != null)
            {
                pintados = new JArray();
                for (int i = 0; i < leidoUv.get_ClassCount(0) && i < valores.Length; i++)
                    pintados.Add(JToken.FromObject(leidoUv.get_Value(0, i, 0)));
            }
            var r = new JObject
            {
                ["valores"] = pintados,
                ["transparentes"] = new JArray(transparentes),
                // La cabecera de la leyenda no se puede elegir: Update() la deja en
                // el nombre crudo del campo y después es de solo lectura
                // (E_INVALIDARG). Se quita en el elemento de leyenda del layout.
                ["cabecera_leyenda"] = "Value"
            };
            // Un valor que no existe en el ráster da ok y no pinta nada: con tabla de atributos
            // se dice cuáles (H-11). Sin tabla no se comprueba, y se dice también.
            var enTabla = ValoresDeLaTabla(raster);
            if (enTabla == null)
                r["valores_comprobados"] = false;
            else
            {
                var ausentes = new JArray(valores.Where(v => !enTabla.Contains(v)).Select(v => (object)v));
                r["valores_comprobados"] = true;
                if (ausentes.Count > 0)
                {
                    r["valores_sin_pixeles"] = ausentes;
                    r["aviso"] = ausentes.Count + " valor(es) pedido(s) no están en la tabla del ráster: esas clases"
                        + " no pintan nada. Ver 'valores_sin_pixeles'.";
                }
            }
            return r;
        }

        private static object ValorDePixel(double v)
        {
            // Un ráster de enteros no casa con un valor decimal: AddValue acepta el
            // object tal cual y luego el Update() no encuentra la clase. Si el valor
            // es entero se manda como entero.
            if (Math.Abs(v - Math.Round(v)) < 1e-9 && Math.Abs(v) < int.MaxValue)
                return (int)Math.Round(v);
            return v;
        }

        private static ISymbol SimboloPlano(IColor color)
        {
            ISimpleFillSymbol relleno = new SimpleFillSymbolClass
            {
                Color = color,
                Style = esriSimpleFillStyle.esriSFSSolid
            };
            // Sin borde: en un ráster el contorno de cada clase es ruido visual.
            ISimpleLineSymbol sinBorde = new SimpleLineSymbolClass
            {
                Style = esriSimpleLineStyle.esriSLSNull
            };
            relleno.Outline = sinBorde;
            return (ISymbol)relleno;
        }

        /// <summary>
        /// Paleta por defecto para categorías: tonos repartidos por el círculo
        /// cromático. Misma decisión que en `set_unique_values_symbology`: en
        /// categórico hay que DISTINGUIR, no ordenar, y una rampa secuencial es
        /// justo lo contrario. Reproducible a propósito (mismos N = mismos colores),
        /// que importa al reexportar una serie de planos.
        /// </summary>
        private static IColor[] PaletaCategorica(int n)
        {
            var salida = new IColor[n];
            for (int i = 0; i < n; i++)
            {
                IHsvColor hsv = new HsvColorClass
                {
                    Hue = (int)Math.Round(360.0 * i / n) % 360,
                    Saturation = 70,
                    Value = 85
                };
                salida[i] = (IColor)hsv;
            }
            return salida;
        }

        private static double[] LeerValores(JToken t, string nombre)
        {
            if (t == null || t.Type == JTokenType.Null)
                return null;
            JArray arr = t as JArray;
            if (arr == null)
                throw new ArgumentException("'" + nombre + "' debe ser una lista de números.");
            var salida = new double[arr.Count];
            for (int i = 0; i < arr.Count; i++)
            {
                if (arr[i].Type != JTokenType.Integer && arr[i].Type != JTokenType.Float)
                    throw new ArgumentException("'" + nombre + "[" + i + "]' no es un número: " + arr[i]);
                salida[i] = (double)arr[i];
            }
            return salida;
        }

        private static JObject AplicarEstirado(IRasterLayer rl, IRaster raster,
            IColor desde, IColor hasta, esriColorRampAlgorithm algoritmo)
        {
            // Mismas estadísticas que el clasificado: el propio error de más abajo
            // dice "suele ser que el ráster no tiene estadísticas calculadas", así
            // que calcularlas aquí y no mandar al usuario a hacerlo a mano.
            JObject estadisticas = AsegurarEstadisticas(raster);

            IRasterStretchColorRampRenderer estirado = new RasterStretchColorRampRendererClass();
            IRasterRenderer render = (IRasterRenderer)estirado;

            render.Raster = raster;

            IAlgorithmicColorRamp rampa = new AlgorithmicColorRampClass
            {
                Algorithm = algoritmo,
                FromColor = desde,
                ToColor = hasta,
                Size = 255
            };
            bool rampaOk;
            rampa.CreateRamp(out rampaOk);
            if (!rampaOk)
                throw new ArgumentException("No se pudo crear la rampa de color con los colores dados.");

            estirado.BandIndex = 0;
            estirado.ColorRamp = rampa;
            try
            {
                render.Update();
            }
            catch (Exception ex)
            {
                throw new ArgumentException("No se pudo aplicar el estirado: " + ex.Message
                    + ". Suele ser que el ráster no tiene estadísticas calculadas.");
            }
            rl.Renderer = render;

            var res = new JObject
            {
                ["banda"] = 0,
            };
            if (estadisticas != null)
                res["estadisticas_calculadas"] = estadisticas;
            return res;
        }

        /// <summary>
        /// Calcula estadísticas de las bandas si faltan. Sin ellas, el renderer
        /// clasificado falla con un E_FAIL de COM que no explica nada.
        ///
        /// Qué deja en disco, medido el 2026-09-23: los PÍXELES no cambian (checksum
        /// de GDAL idéntico antes y después); ArcMap guarda al liberar el ráster
        /// mínimo/máximo/media/desviación como metadatos GDAL DENTRO del TIFF (el
        /// fichero crece: +269 KB en uno de 2 GB) y el histograma en un .aux.xml al
        /// lado. Es información derivada e invariable: se calcula una vez (~50 s en
        /// 2 GB) y después es instantáneo. En una carpeta sin escritura no se puede
        /// guardar y se recalcula en cada llamada. Devuelve null si no calculó nada,
        /// o el detalle para la respuesta: que el fichero crezca no puede ser mudo.
        /// </summary>
        private static JObject AsegurarEstadisticas(IRaster raster)
        {
            IRasterBandCollection bandas = raster as IRasterBandCollection;
            if (bandas == null)
                return null;
            var reloj = System.Diagnostics.Stopwatch.StartNew();
            int calculadas = 0;
            for (int i = 0; i < bandas.Count; i++)
            {
                IRasterBand banda = bandas.Item(i);
                bool tiene;
                banda.HasStatistics(out tiene);
                if (tiene)
                    continue;
                try
                {
                    banda.ComputeStatsAndHist();
                    calculadas++;
                    Log.Info("Estadísticas calculadas para la banda " + i + " del ráster.");
                }
                catch (Exception ex)
                {
                    // No es fatal: se deja que falle después con su mensaje, pero
                    // queda anotado el motivo.
                    Log.Error("No se pudieron calcular estadísticas de la banda " + i, ex);
                }
            }
            if (calculadas == 0)
                return null;
            return new JObject
            {
                ["bandas"] = calculadas,
                ["segundos"] = Math.Round(reloj.Elapsed.TotalSeconds, 1),
                ["nota"] = "El ráster no tenía estadísticas y se han calculado. Los píxeles no "
                    + "cambian; ArcMap las guarda con el ráster al liberarlo (metadatos dentro "
                    + "del TIFF y histograma en .aux.xml), así que la próxima vez será "
                    + "instantáneo. Si la carpeta no admite escritura, se recalcularán cada vez."
            };
        }

        /// <summary>
        /// Traduce el nombre del algoritmo de rampa. Por defecto CIE Lab, NO HSV.
        ///
        /// El motivo, medido el 2026-09-04: `esriHSVAlgorithm` interpola el TONO
        /// entre los dos extremos recorriendo la rueda de color, y pasa por todos
        /// los tonos intermedios. De rojo oscuro (~352°) a rosa pálido (~19°),
        /// separados 27° por el lado corto, salía rojo → morado → turquesa →
        /// verde → rosa: un arcoíris del que no se puede leer ningún orden. Con
        /// tres pares de extremos distintos, los tres en arcoíris.
        ///
        /// CIE Lab interpola en un espacio perceptualmente uniforme: no da vueltas
        /// por la rueda y el resultado es una secuencia que sí se lee como orden,
        /// que es justo lo que necesita la cartografía cuantitativa (NDVI,
        /// anomalías, FCC, P95, pendientes). Se deja HSV alcanzable por si alguien
        /// lo quiere a propósito, pero deja de ser el comportamiento por defecto.
        /// </summary>
        internal static esriColorRampAlgorithm LeerAlgoritmo(JToken t)
        {
            string nombre = ((string)t ?? "cielab").ToLowerInvariant().Replace(" ", "");
            switch (nombre)
            {
                case "cielab":
                case "lab":
                    return esriColorRampAlgorithm.esriCIELabAlgorithm;
                case "lablch":
                case "lch":
                    return esriColorRampAlgorithm.esriLabLChAlgorithm;
                case "hsv":
                    return esriColorRampAlgorithm.esriHSVAlgorithm;
                default:
                    throw new ArgumentException("'algoritmo' debe ser 'cielab' (por defecto), "
                        + "'lablch' o 'hsv'. Recibido: " + nombre
                        + ". Ojo con 'hsv': interpola dando la vuelta a la rueda de color y "
                        + "produce arcoíris, no secuencias legibles.");
            }
        }

        /// <summary>N colores interpolados entre dos extremos. Compartido con la
        /// simbología vectorial (graduada y categórica), que hasta ahora construía
        /// su propia rampa en HSV y además IGNORABA el `ok` de CreateRamp: con unos
        /// colores que la rampa no admite salía una leyenda entera del color final
        /// sin decir una palabra.</summary>
        internal static IColor[] ConstruirRampa(IColor desde, IColor hasta, int n,
            esriColorRampAlgorithm algoritmo)
        {
            if (n <= 0)
                return new IColor[0];
            // Una sola clase no es una rampa: CreateRamp con Size=1 no es fiable y
            // el color que corresponde es el del extremo final.
            if (n == 1)
                return new[] { hasta };

            IAlgorithmicColorRamp rampa = new AlgorithmicColorRampClass
            {
                Algorithm = algoritmo,
                FromColor = desde,
                ToColor = hasta,
                Size = n
            };
            bool ok;
            rampa.CreateRamp(out ok);
            if (!ok)
                throw new ArgumentException("No se pudo crear la rampa de color con los colores dados.");

            IEnumColors enumerados = rampa.Colors;
            enumerados.Reset();
            var salida = new IColor[n];
            for (int i = 0; i < n; i++)
                salida[i] = enumerados.Next() ?? hasta;
            return salida;
        }

        /// <summary>
        /// Lee `colores`: una lista de N colores [R,G,B], uno por clase. Devuelve
        /// null si no se ha dado, para que quien llama caiga a la rampa.
        /// </summary>
        private static IColor[] LeerPaleta(JToken t, int nClases)
        {
            JArray arr = t as JArray;
            // Dado pero sin forma de lista ("#FF0000"): antes caía en silencio a la rampa
            // (H-11, revisión 2026-12-09), contra la doctrina de Parametros.cs.
            if (arr == null && Parametros.Dado(t))
                throw new ArgumentException("'colores' es una lista de colores, uno por clase "
                    + "(ej. [\"#FF0000\", [0, 128, 0]]); se recibió " + t.Type + ".");
            if (arr == null || arr.Count == 0)
                return null;
            if (arr.Count != nClases)
                throw new ArgumentException("'colores' trae " + arr.Count + " colores y la "
                    + "clasificación ha salido con " + nClases + " clases. Tienen que ser "
                    + "tantos como clases, o no darlo y usar la rampa.");
            var salida = new IColor[nClases];
            for (int i = 0; i < nClases; i++)
                salida[i] = Parametros.LeerColor(arr[i], "colores[" + i + "]", 128, 128, 128);
            return salida;
        }

        /// <summary>
        /// Lee `etiquetas`: los rótulos de leyenda, uno por clase. Cuando los
        /// cortes vienen de percentiles o de una reclasificación, el número del
        /// corte no dice nada útil ("1 – 2") y el rótulo que sirve es el de
        /// significado ("Defoliación fuerte"). Null si no se ha dado.
        /// </summary>
        private static string[] LeerEtiquetas(JToken t, int nClases)
        {
            JArray arr = t as JArray;
            // En modo 'unico' "auto" no significa nada (no hay cortes de los que sacarlas): se
            // ignoraba en silencio (H-11). Las etiquetas por defecto ya son los valores.
            if (arr == null && Parametros.Dado(t))
                throw new ArgumentException("'etiquetas' aquí es una lista de rótulos, uno por clase; "
                    + "\"auto\" solo vale en modo 'clasificado'. Sin 'etiquetas', cada clase lleva su valor.");
            if (arr == null || arr.Count == 0)
                return null;
            if (arr.Count != nClases)
                throw new ArgumentException("'etiquetas' trae " + arr.Count + " rótulos y la "
                    + "clasificación ha salido con " + nClases + " clases.");
            var salida = new string[nClases];
            for (int i = 0; i < nClases; i++)
                salida[i] = (string)arr[i] ?? "";
            return salida;
        }

        private static string Etiqueta(double valor)
        {
            return valor.ToString(Math.Abs(valor) >= 100 ? "0.#" : "0.###",
                CultureInfo.InvariantCulture);
        }

    }
}
