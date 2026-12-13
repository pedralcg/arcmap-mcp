using System;
using System.Collections.Generic;
using ESRI.ArcGIS.Carto;
using ESRI.ArcGIS.Display;
using ESRI.ArcGIS.esriSystem;
using ESRI.ArcGIS.Geometry;
using Newtonsoft.Json.Linq;

namespace ArcmapMcp.AddIn.Handlers
{
    /// <summary>
    /// describe_layout — la composición leída de la sesión, con medidas y estilo: lo que hace falta para
    /// calcar un plano en otra herramienta (QGIS) sin medir sobre una imagen.
    ///
    /// Motivo (2026-11-26): para pasar un plano a QGIS, list_layout_elements daba nombre, tipo y texto.
    /// Posiciones y tamaños hubo que sacarlos con arcpy sobre la COPIA en disco (lo no guardado no
    /// salía); los colores de los bordes, muestreando píxeles de un PNG a 300 ppp; y la negrita, la
    /// cuadrícula y el borde de los marcos de datos, a ojo. arcpy no expone nada de eso.
    ///
    /// Solo lectura. Cada propiedad se lee por separado y lo que ArcObjects no da se omite en vez de
    /// tumbar la llamada: un plano con un elemento raro no debe dejar sin describir los demás.
    /// Medidas en unidades de página (las de `pagina.unidades`), redondeadas a 3 decimales.
    /// </summary>
    internal static class DescripcionLayoutHandlers
    {
        private const int MaxVertices = 64;

        public static JObject DescribeLayout(JObject parameters)
        {
            Documento doc = Documento.Actual();
            IPage page = doc.PageLayout.Page;
            double w = 0, h = 0;
            page.QuerySize(out w, out h);
            var pagina = new JObject
            {
                ["ancho"] = R(w),
                ["alto"] = R(h),
                ["unidades"] = Unidades(page.Units),
                ["orientacion"] = page.Orientation == 2 ? "horizontal" : "vertical",
            };

            IDisplay pantalla = null;
            try { pantalla = doc.PantallaLayout(); }
            catch { /* sin pantalla, los textos se miden por su geometría de anclaje */ }

            var elementos = new JArray();
            foreach (LayoutHandlers.ElementoLayout e in LayoutHandlers.ElementosFiltrados(parameters, doc))
                elementos.Add(Describir(e, pantalla));

            return Protocol.Result(new JObject
            {
                ["pagina"] = pagina,
                ["num"] = elementos.Count,
                ["elementos"] = elementos
            });
        }

        private static JObject Describir(LayoutHandlers.ElementoLayout e, IDisplay pantalla)
        {
            IElement el = e.Elemento;
            var r = new JObject
            {
                ["nombre"] = e.Nombre,
                ["tipo"] = LayoutHandlers.ClasificarElemento(el),
                ["grupo"] = e.Grupo,
            };
            Poner(r, "caja", () => Caja(el, pantalla));
            // Existen pero no ocupan sitio en la página (12 marcadores huérfanos en un plano real):
            // se dice, en vez de inventar una caja o callarlos.
            if (r["caja"] == null && !(el is IGroupElement))
                r["sin_posicion"] = true;

            ITextElement te = el as ITextElement;
            if (te != null)
            {
                r["texto"] = te.Text;
                Poner(r, "estilo", () => Texto(te.Symbol));
                return r;
            }
            IMapFrame mf = el as IMapFrame;
            if (mf != null)
            {
                Poner(r, "data_frame", () => MarcoDatos(mf));
                Poner(r, "marco", () => Marco(el as IFrameProperties));
                Poner(r, "cuadriculas", () => Cuadriculas(mf as IMapGrids));
                return r;
            }
            IMapSurroundFrame msf = el as IMapSurroundFrame;
            if (msf != null)
            {
                Poner(r, "marco", () => Marco(el as IFrameProperties));
                Poner(r, "contenido", () => Envolvente(msf.MapSurround));
                return r;
            }
            IPictureElement pe = el as IPictureElement;
            if (pe != null)
            {
                Poner(r, "imagen", () => Imagen(pe));
                Poner(r, "marco", () => Marco(el as IFrameProperties));
                return r;
            }
            IGroupElement grp = el as IGroupElement;
            if (grp != null)
            {
                r["tipo"] = "GroupElement";
                Poner(r, "num_hijos", () => grp.ElementCount);
                return r;
            }
            Poner(r, "grafico", () => Grafico(el));
            return r;
        }

        // ---------------------------------------------------------------- tipos de elemento

        private static JObject MarcoDatos(IMapFrame mf)
        {
            IMap map = mf.Map;
            var r = new JObject { ["nombre"] = map.Name };
            Poner(r, "escala", () => R(map.MapScale));
            Poner(r, "extension", () => Envelope(((IActiveView)map).Extent));
            Poner(r, "crs", () =>
            {
                ISpatialReference sr = map.SpatialReference;
                if (sr == null)
                    return null;
                return new JObject { ["nombre"] = sr.Name, ["wkid"] = sr.FactoryCode };
            });
            Poner(r, "rectangulos_localizador", () => mf.LocatorRectangleCount);
            return r;
        }

        private static JArray Cuadriculas(IMapGrids grids)
        {
            if (grids == null || grids.MapGridCount == 0)
                return null;
            var a = new JArray();
            for (int i = 0; i < grids.MapGridCount; i++)
            {
                IMapGrid g = grids.get_MapGrid(i);
                var c = new JObject { ["nombre"] = g.Name, ["visible"] = g.Visible };
                c["clase"] = g is IGraticule ? "graticula" : g is IMeasuredGrid ? "medida"
                    : g is IIndexGrid ? "indice" : "otra";
                IMeasuredGrid mg = g as IMeasuredGrid;
                if (mg != null)
                {
                    Poner(c, "intervalo_x", () => R(mg.XIntervalSize));
                    Poner(c, "intervalo_y", () => R(mg.YIntervalSize));
                    Poner(c, "origen_x", () => R(mg.XOrigin));
                    Poner(c, "origen_y", () => R(mg.YOrigin));
                    Poner(c, "unidades", () => Unidades(mg.Units));
                }
                // Estilo de la cuadrícula: con LineSymbol son líneas; sin él y con marca en las
                // intersecciones es el estilo «cruces» de ArcMap; si no, solo marcas en el borde.
                Poner(c, "lineas", () => Linea(g.LineSymbol));
                Poner(c, "marca_interseccion", () => Marcador(g.TickMarkSymbol));
                // Dentro de Poner (H-15): fuera, si lanzaba, se perdían TODAS las cuadrículas del marco.
                Poner(c, "estilo", () => g.LineSymbol != null ? "lineas" : g.TickMarkSymbol != null ? "cruces" : "solo_marcas");
                Poner(c, "marcas_borde", () =>
                {
                    var m = new JObject { ["longitud"] = R(g.TickLength) };
                    Poner(m, "linea", () => Linea(g.TickLineSymbol));
                    m["lados"] = Lados((ref bool vi, ref bool va, ref bool vd, ref bool vb) => g.QueryTickVisibility(ref vi, ref va, ref vd, ref vb));
                    return m;
                });
                Poner(c, "etiquetas", () =>
                {
                    IGridLabel lbl = g.LabelFormat;
                    if (lbl == null)
                        return null;
                    var l = Fuente(lbl.Font, null);
                    Poner(l, "color", () => Parametros.Hex(lbl.Color));
                    Poner(l, "separacion", () => R(lbl.LabelOffset));
                    l["lados"] = Lados((ref bool vi, ref bool va, ref bool vd, ref bool vb) => g.QueryLabelVisibility(ref vi, ref va, ref vd, ref vb));
                    return l;
                });
                Poner(c, "borde", () =>
                {
                    ISimpleMapGridBorder sb = g.Border as ISimpleMapGridBorder;
                    if (sb != null)
                        return new JObject { ["tipo"] = "simple", ["linea"] = Linea(sb.LineSymbol) };
                    return g.Border == null ? null : new JObject { ["tipo"] = "calibrado" };
                });
                a.Add(c);
            }
            return a;
        }

        private static JObject Envolvente(IMapSurround s)
        {
            if (s == null)
                return null;
            var r = new JObject { ["clase"] = "otro", ["nombre"] = s.Name };
            ILegend lg = s as ILegend;
            if (lg != null)
            {
                r["clase"] = "leyenda";
                Poner(r, "titulo", () => lg.Title);
                Poner(r, "entradas", () =>
                {
                    var a = new JArray();
                    for (int i = 0; i < lg.ItemCount; i++)
                    {
                        ILegendItem it = lg.get_Item(i);
                        var item = new JObject { ["capa"] = it.Layer != null ? it.Layer.Name : null };
                        Poner(item, "columna_nueva", () => it.NewColumn);
                        Poner(item, "texto_capa", () => Texto(it.LayerNameSymbol));
                        Poner(item, "texto_etiquetas", () => Texto(it.LegendClassFormat.LabelSymbol));
                        a.Add(item);
                    }
                    return a;
                });
                return r;
            }
            INorthArrow na = s as INorthArrow;
            if (na != null)
            {
                r["clase"] = "norte";
                Poner(r, "tamano", () => R(na.Size));
                Poner(r, "color", () => Parametros.Hex(na.Color));
                Poner(r, "angulo_calibracion", () => R(na.CalibrationAngle));
                IMarkerNorthArrow mna = s as IMarkerNorthArrow;
                if (mna != null)
                    Poner(r, "marcador", () => Marcador(mna.MarkerSymbol));
                return r;
            }
            IScaleBar sb = s as IScaleBar;
            if (sb != null)
            {
                r["clase"] = "escala_grafica";
                Poner(r, "unidades", () => Unidades(sb.Units));
                Poner(r, "division", () => R(sb.Division));
                Poner(r, "divisiones", () => (int)sb.Divisions);
                Poner(r, "subdivisiones", () => (int)sb.Subdivisions);
                Poner(r, "alto_barra", () => R(sb.BarHeight));
                Poner(r, "color", () => Parametros.Hex(sb.BarColor));
                Poner(r, "texto_etiquetas", () => Texto(sb.LabelSymbol));
                Poner(r, "texto_unidades", () => Texto(sb.UnitLabelSymbol));
                Poner(r, "rotulo_unidades", () => sb.UnitLabel);
                return r;
            }
            IScaleText st = s as IScaleText;
            if (st != null)
            {
                r["clase"] = "escala_texto";
                Poner(r, "texto", () => Texto(st.Symbol));
            }
            return r;
        }

        private static JObject Imagen(IPictureElement pe)
        {
            var r = new JObject { ["incrustada"] = pe.SavePictureInDocument };
            IPictureElement4 pe4 = pe as IPictureElement4;
            if (pe4 != null)
                Poner(r, "fuente", () => string.IsNullOrEmpty(pe4.Path) ? null : pe4.Path);
            IPictureElement2 pe2 = pe as IPictureElement2;
            if (pe2 != null)
            {
                Poner(r, "vectorial", () => pe2.IsVector);
                Poner(r, "tamano_px", () =>
                {
                    // QueryIntrinsicSize da puntos a 72 por pulgada y aquí se pasan a 96 ppp. Con una
                    // imagen guardada a otra resolución no coincide con los píxeles reales: para
                    // esos, extract_picture (ancho_px/alto_px), que los mide (H-15).
                    double ancho = 0, alto = 0;
                    pe2.QueryIntrinsicSize(ref ancho, ref alto);
                    return new JArray((int)Math.Round(ancho * 96 / 72), (int)Math.Round(alto * 96 / 72));
                });
            }
            return r;
        }

        private static JObject Grafico(IElement el)
        {
            var r = new JObject();
            IGeometry g = el.Geometry;
            string forma = el is IRectangleElement ? "rectangulo"
                : el is ICircleElement ? "circulo"
                : el is IEllipseElement ? "elipse"
                : el is ILineElement ? "linea"
                : el is IMarkerElement ? "marcador"
                : g is IPolygon ? "poligono"
                : g is IPolyline ? "linea" : g != null ? g.GeometryType.ToString() : "?";
            r["forma"] = forma;
            Poner(r, "vertices", () => Vertices(g));
            IFillShapeElement fse = el as IFillShapeElement;
            if (fse != null)
                Poner(r, "relleno", () => Relleno(fse.Symbol));
            ILineElement le = el as ILineElement;
            if (le != null)
                Poner(r, "linea", () => Linea(le.Symbol));
            IMarkerElement me = el as IMarkerElement;
            if (me != null)
                Poner(r, "marcador", () => Marcador(me.Symbol));
            Poner(r, "marco", () => Marco(el as IFrameProperties));
            return r;
        }

        // ---------------------------------------------------------------- símbolos

        private static JObject Marco(IFrameProperties fp)
        {
            if (fp == null)
                return null;
            var r = new JObject();
            Poner(r, "borde", () =>
            {
                ISymbolBorder b = fp.Border as ISymbolBorder;
                if (b == null)
                    return null;
                JObject o = Linea(b.LineSymbol) ?? new JObject();
                o["separacion"] = R(b.Gap);
                o["redondeo_pct"] = R(b.CornerRounding);
                return o;
            });
            Poner(r, "fondo", () =>
            {
                ISymbolBackground b = fp.Background as ISymbolBackground;
                if (b == null)
                    return null;
                JObject o = Relleno(b.FillSymbol) ?? new JObject();
                o["separacion"] = R(b.Gap);
                o["redondeo_pct"] = R(b.CornerRounding);
                return o;
            });
            Poner(r, "sombra", () => fp.Shadow != null ? (JToken)true : null);
            return r.Count == 0 ? null : r;
        }

        private static JObject Linea(ILineSymbol s)
        {
            if (s == null)
                return null;
            // Con estilo nulo el Color es un valor muerto: no se informa un color que no se ve (H-05).
            bool nula = SymbolHandlers.LineaNula(s);
            var r = new JObject { ["color"] = nula ? null : Parametros.Hex(s.Color), ["ancho"] = R(s.Width) };
            ISimpleLineSymbol sl = s as ISimpleLineSymbol;
            if (sl != null)
                r["estilo"] = EstiloLinea(sl.Style);
            IMultiLayerLineSymbol ml = s as IMultiLayerLineSymbol;
            if (ml != null && ml.LayerCount > 1)
                r["capas"] = ml.LayerCount;
            return r;
        }

        private static JObject Relleno(IFillSymbol s)
        {
            if (s == null)
                return null;
            var r = new JObject { ["color"] = Parametros.Hex(s.Color) };
            ISimpleFillSymbol sf = s as ISimpleFillSymbol;
            if (sf != null)
            {
                r["hueco"] = sf.Style == esriSimpleFillStyle.esriSFSHollow;
                if (r.Value<bool>("hueco"))
                    r["color"] = null; // con Style hueco no se dibuja, valga lo que valga Color
            }
            Poner(r, "contorno", () => Linea(s.Outline));
            IMultiLayerFillSymbol ml = s as IMultiLayerFillSymbol;
            if (ml != null && ml.LayerCount > 1)
                r["capas"] = ml.LayerCount;
            return r;
        }

        private static JObject Marcador(IMarkerSymbol s)
        {
            if (s == null)
                return null;
            var r = new JObject { ["color"] = Parametros.Hex(s.Color), ["tamano"] = R(s.Size) };
            Poner(r, "angulo", () => R(s.Angle));
            ICharacterMarkerSymbol cm = s as ICharacterMarkerSymbol;
            if (cm != null)
            {
                Poner(r, "fuente", () => cm.Font != null ? cm.Font.Name : null);
                r["caracter"] = cm.CharacterIndex;
            }
            ISimpleMarkerSymbol sm = s as ISimpleMarkerSymbol;
            if (sm != null)
                r["estilo"] = sm.Style.ToString().Replace("esriSMS", "");
            return r;
        }

        private static JObject Texto(ITextSymbol s)
        {
            if (s == null)
                return null;
            JObject r = Fuente(s.Font, s.Size);
            Poner(r, "color", () => Parametros.Hex(s.Color));
            Poner(r, "alineacion", () => s.HorizontalAlignment.ToString().Replace("esriTHA", "").ToLowerInvariant());
            Poner(r, "angulo", () => R(s.Angle));
            Poner(r, "halo", () =>
            {
                IMask m = s as IMask;
                if (m == null || m.MaskStyle != esriMaskStyle.esriMSHalo)
                    return null;
                var o = new JObject { ["tamano"] = R(m.MaskSize) };
                Poner(o, "color", () => m.MaskSymbol != null ? Parametros.Hex(m.MaskSymbol.Color) : null);
                return o;
            });
            return r;
        }

        /// <summary>Tamaño del símbolo si se da (es el que dibuja), y si no el de la fuente.</summary>
        private static JObject Fuente(stdole.IFontDisp f, double? tamano)
        {
            var r = new JObject();
            if (f != null)
            {
                Poner(r, "fuente", () => f.Name);
                Poner(r, "negrita", () => f.Bold);
                Poner(r, "cursiva", () => f.Italic);
                if (tamano == null)
                    Poner(r, "tamano", () => R((double)f.Size));
            }
            if (tamano != null)
                r["tamano"] = R(tamano.Value);
            return r;
        }

        // ---------------------------------------------------------------- geometría y utilidades

        private static JArray Caja(IElement el, IDisplay pantalla)
        {
            // Los textos se miden por lo que ocupan DIBUJADOS (QueryBounds, que necesita pantalla); el
            // resto, por su geometría, que en marcos, imágenes y gráficos es la caja.
            // Un marcador también: su geometría es un punto, sin tamaño.
            IGeometry g = el.Geometry;
            if (g == null || g.IsEmpty)
                return null;
            if ((el is ITextElement || g is IPoint) && pantalla != null)
            {
                IEnvelope env = new EnvelopeClass();
                el.QueryBounds(pantalla, env);
                JArray medida = Envelope(env);
                if (medida != null)
                    return medida;
            }
            return Envelope(g.Envelope);
        }

        private static JArray Vertices(IGeometry g)
        {
            IPointCollection pc = g as IPointCollection;
            if (pc == null || el_es_rectangulo_simple(pc))
                return null;
            var a = new JArray();
            int n = Math.Min(pc.PointCount, MaxVertices);
            for (int i = 0; i < n; i++)
            {
                IPoint p = pc.get_Point(i);
                a.Add(new JArray(R(p.X), R(p.Y)));
            }
            return a;
        }

        /// <summary>Un rectángulo ya queda dicho por la caja; sus 5 vértices solo repiten.</summary>
        private static bool el_es_rectangulo_simple(IPointCollection pc)
        {
            if (pc.PointCount != 5)
                return false;
            var xs = new HashSet<double>();
            var ys = new HashSet<double>();
            for (int i = 0; i < 5; i++)
            {
                xs.Add(Math.Round(pc.get_Point(i).X, 6));
                ys.Add(Math.Round(pc.get_Point(i).Y, 6));
            }
            return xs.Count == 2 && ys.Count == 2;
        }

        private static JArray Envelope(IEnvelope e)
        {
            if (e == null || e.IsEmpty)
                return null;
            // Una envolvente sin dato real no siempre dice IsEmpty: llega con el centinela de
            // ArcObjects (−2147483648 / 10000 = −214748,365 cm), como en los marcadores de un plano real.
            foreach (double v in new[] { e.XMin, e.YMin, e.XMax, e.YMax })
                if (double.IsNaN(v) || double.IsInfinity(v) || Math.Abs(v) > 1e5)
                    return null;
            return new JArray(R(e.XMin), R(e.YMin), R(e.XMax), R(e.YMax));
        }

        private delegate void Visibilidad(ref bool izquierda, ref bool arriba, ref bool derecha, ref bool abajo);

        /// <summary>IMapGrid.QueryXxxVisibility(ref izquierda, ref arriba, ref derecha, ref abajo).</summary>
        private static JObject Lados(Visibilidad leer)
        {
            bool i = false, a = false, d = false, b = false;
            leer(ref i, ref a, ref d, ref b);
            return new JObject { ["izquierda"] = i, ["derecha"] = d, ["arriba"] = a, ["abajo"] = b };
        }

        private static string Unidades(esriUnits u)
        {
            return u.ToString().Replace("esri", "").ToLowerInvariant();
        }

        private static string EstiloLinea(esriSimpleLineStyle s)
        {
            switch (s)
            {
                case esriSimpleLineStyle.esriSLSSolid: return "continua";
                case esriSimpleLineStyle.esriSLSDash: return "discontinua";
                case esriSimpleLineStyle.esriSLSDot: return "punteada";
                case esriSimpleLineStyle.esriSLSDashDot: return "raya_punto";
                case esriSimpleLineStyle.esriSLSDashDotDot: return "raya_punto_punto";
                case esriSimpleLineStyle.esriSLSNull: return "sin_linea";
                default: return s.ToString();
            }
        }

        private static double R(double v)
        {
            return Math.Round(v, 3);
        }

        /// <summary>Lee una propiedad y la pone si sale; si ArcObjects lanza o da null, la omite.</summary>
        private static void Poner(JObject destino, string clave, Func<object> leer)
        {
            try
            {
                object v = leer();
                if (v == null)
                    return;
                destino[clave] = v as JToken ?? JToken.FromObject(v);
            }
            catch { /* la propiedad no aplica a este elemento o ArcObjects no la da */ }
        }
    }
}
