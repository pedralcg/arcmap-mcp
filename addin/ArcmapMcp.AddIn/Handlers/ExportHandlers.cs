using System;
using System.IO;
using ESRI.ArcGIS.ArcMapUI;
using ESRI.ArcGIS.Carto;
using ESRI.ArcGIS.Display;
using ESRI.ArcGIS.esriSystem;
using ESRI.ArcGIS.Framework;
using ESRI.ArcGIS.Geometry;
using ESRI.ArcGIS.Output;
using Newtonsoft.Json.Linq;

namespace ArcmapMcp.AddIn.Handlers
{
    /// <summary>
    /// export_pdf / export_jpg / export_view_png — contrato JSON que esperan los
    /// schemas del servidor MCP. Gotcha .NET vs arcpy: IActiveView.Output solo dibuja con
    /// garantías la vista ACTIVA (arcpy renderizaba el layout en frío), así que si
    /// la vista pedida no es la activa se CAMBIA temporalmente con el setter de
    /// IMxDocument.ActiveView y se restaura en finally. El dibujado pasa por
    /// ITrackCancel: ESC en ArcMap aborta sin matar el puente.
    /// </summary>
    internal static class ExportHandlers
    {
        private const double ScreenDpi = 96.0;

        /// <summary>Rango admitido de dpi. El techo no es capricho: 1200 dpi sobre un
        /// A1 son ~2.000 millones de píxeles, y ArcMap es un proceso de 32 bits —
        /// eso no es un export lento, es un OutOfMemory que se lleva la sesión por
        /// delante. Mejor decirlo que intentarlo.</summary>
        private const int DpiMin = 24;
        private const int DpiMax = 600;

        public static JObject ExportPdf(JObject parameters)
        {
            string salida = Parametros.RutaDeSalida(parameters["salida"], "salida", new[] { ".pdf" });
            int dpi = Parametros.LeerEntero(parameters["dpi"], "dpi", 300, DpiMin, DpiMax);
            return Exportado(new ExportPDFClass(), parameters, salida, dpi, true, 0, 0, null);
        }

        public static JObject ExportJpg(JObject parameters)
        {
            string salida = Parametros.RutaDeSalida(parameters["salida"], "salida", new[] { ".jpg", ".jpeg" });
            int dpi = Parametros.LeerEntero(parameters["dpi"], "dpi", 230, DpiMin, DpiMax);
            IExport export = new ExportJPEGClass();
            ((IExportJPEG)export).Quality = 95;
            return Exportado(export, parameters, salida, dpi, true, 0, 0, null);
        }

        public static JObject ExportViewPng(JObject parameters)
        {
            string salida = Parametros.RutaDeSalida(parameters["salida"], "salida", new[] { ".png" });
            int dpi = Parametros.LeerEntero(parameters["dpi"], "dpi", 150, DpiMin, DpiMax);
            string modo = ((string)parameters["modo"] ?? "vista").ToLowerInvariant();
            // 0 = derivar del aspect ratio del frame. El techo es por el mismo motivo
            // que el de dpi: el bitmap se monta entero en memoria de 32 bits.
            int ancho = Parametros.LeerEntero(parameters["ancho"], "ancho", 0, 0, 10000);
            int alto = Parametros.LeerEntero(parameters["alto"], "alto", 0, 0, 10000);
            return Exportado(new ExportPNGClass(), parameters, salida, dpi, modo == "layout", ancho, alto,
                new JObject { ["modo"] = modo });
        }

        /// <summary>
        /// Envoltorio común de las tres tools: comprueba la sobrescritura, exporta a
        /// un TEMPORAL junto al destino y solo al final lo mueve encima.
        ///
        /// El temporal es el arreglo de una pérdida de datos real: al cancelar con
        /// ESC se hacía `File.Delete(salida)` sin mirar si ese fichero existía ANTES,
        /// así que reexportar un plano y arrepentirse borraba el plano bueno. Con el
        /// temporal, una cancelación no toca lo que había.
        ///
        /// `sobrescribir` va a TRUE por defecto en los export, a diferencia de
        /// save_mxd_as: una serie de planos se reexporta encima una y otra vez, y
        /// pedir permiso cada vez rompería ese flujo. Lo que sí cambia es que la
        /// respuesta DICE si se pisó algo (`sobrescrito`).
        /// </summary>
        private static JObject Exportado(IExport export, JObject parameters, string salida, int dpi,
                                         bool quierenLayout, int anchoPx, int altoPx, JObject extra)
        {
            bool sobrescribir = Parametros.LeerBool(parameters["sobrescribir"], "sobrescribir", true);
            bool sobrescrito = Parametros.ComprobarSobrescritura(salida, sobrescribir, "sobrescribir");

            string tmp = TemporalJuntoA(salida);
            string aviso;
            try
            {
                aviso = Exportar(export, tmp, dpi, quierenLayout, anchoPx, altoPx);
            }
            catch (Exception ex)
            {
                Borrar(tmp);
                if (!EsPendiente(ex))
                    throw;
                // Se devuelve AL MOMENTO y se deja la espera al servidor MCP, que
                // reintenta desde fuera. Esperar aquí era el fallo: este código corre en
                // el hilo de ArcMap, dentro de la llamada del puente, y el DoEvents con
                // el que se "dejaba dibujar" metía el dibujado pendiente dentro de este
                // handler. Con etiquetas ese dibujado anidado no terminaba nunca: ArcMap
                // colgado tres veces el 2026-09-25, con Esc sin efecto y el mapa en
                // blanco. El mismo export, con ArcMap libre 20 s en su propio bucle de
                // mensajes, salió en 0,8 s.
                Log.Info("Export con E_PENDING: el mapa sigue dibujando; se devuelve para que el"
                         + " servidor reintente desde fuera.");
                throw new InvalidOperationException(Dibujando
                    + "ArcMap aún está dibujando el mapa (E_PENDING, 0x8000000A): el export no se ha"
                    + " hecho y el fichero de destino no se ha tocado. El servidor MCP reintenta solo;"
                    + " si ves este mensaje es que el mapa no terminó de dibujar en su margen (capas"
                    + " WMS o rásters pesados): espera y repite.", ex);
            }

            // Con reintentos: un destino en Dropbox o abierto en un visor suelta el
            // bloqueo en décimas de segundo. El 2026-10-01 (un expediente real) un solo intento
            // falló y dejó el temporal junto al plano, porque el borrado del temporal
            // también falló (Dropbox bloquea cada fichero nuevo al sincronizarlo) y
            // Borrar() se lo calla. Sleep corto y sin DoEvents: ver el E_PENDING arriba.
            //
            // El destino viejo NO se borra antes de tener el nuevo en su sitio: se aparta con
            // un rename, entra el nuevo y solo entonces se borra el apartado. Borrándolo
            // primero, en SMB o en la unidad de Drive un fichero abierto en un visor queda
            // «pendiente de borrar»: File.Exists sigue diciendo que está, el código creía
            // que el viejo seguía ahí y borraba el temporal, y al cerrar el visor se perdían
            // los dos (revisión del 2026-10-01).
            Exception ultimo = null;
            string apartado = null;
            for (int intento = 0; intento < 4; intento++)
            {
                if (intento > 0)
                    System.Threading.Thread.Sleep(250 * intento);
                try
                {
                    if (apartado == null && File.Exists(salida))
                    {
                        string destinoApartado = TemporalJuntoA(salida) + ".viejo";
                        File.Move(salida, destinoApartado);
                        apartado = destinoApartado;
                    }
                    File.Move(tmp, salida);
                    ultimo = null;
                    break;
                }
                catch (Exception ex) { ultimo = ex; }
            }
            if (ultimo != null)
            {
                // El nuevo no entró: el viejo vuelve a su sitio, si se había apartado.
                if (apartado != null && !File.Exists(salida))
                {
                    try { File.Move(apartado, salida); apartado = null; }
                    catch (Exception exVuelta)
                    {
                        // Ni entra el nuevo ni vuelve el viejo: los dos se conservan.
                        throw new InvalidOperationException("La exportación terminó pero no se pudo escribir "
                            + salida + " tras 4 intentos (" + ultimo.Message + "), ni devolver a su sitio el"
                            + " plano anterior (" + exVuelta.Message + "). No se ha borrado nada: el plano NUEVO"
                            + " está en " + tmp + " y el ANTERIOR en " + apartado + ". Renombra el que quieras"
                            + " cuando se libere el bloqueo.", ultimo);
                    }
                }
                bool quedaTemporal = !BorrarConReintentos(tmp);
                throw new InvalidOperationException("La exportación terminó pero no se pudo escribir "
                    + salida + " tras 4 intentos (¿abierto en otro programa o sincronizándose?): "
                    + ultimo.Message
                    + (quedaTemporal
                        ? ". Tampoco se pudo borrar el temporal, que sigue en " + tmp + ": bórralo a mano."
                        : ""), ultimo);
            }

            // QUÉ se ha exportado. Estas tools exportan SIEMPRE el documento abierto, y
            // hasta la 2.12.0 la respuesta no lo decía: el 2026-09-22 una llamada con un
            // `mxd=` que la tool no admite exportó en silencio OTRO plano con `ok: true`,
            // y solo el tamaño del fichero lo delató. Un export que no dice qué ha
            // exportado no es verificable.
            string documento = null;
            try { documento = ArcSession.MxdPath(ArcSession.App()); } catch { }
            var inner = new JObject
            {
                ["salida"] = salida,
                ["documento"] = documento ?? "(documento sin guardar)",
                ["dpi"] = dpi,
                ["sobrescrito"] = sobrescrito
            };
            if (extra != null)
                foreach (var prop in extra)
                    inner[prop.Key] = prop.Value;
            if (aviso != null)
                inner["aviso"] = aviso;
            // El plano nuevo ya está en su sitio: ahora sí se borra el apartado. Si sigue
            // abierto en un visor, se queda y se dice, en vez de dejarlo huérfano.
            if (apartado != null && !BorrarConReintentos(apartado))
                inner["aviso_plano_anterior"] = "El plano nuevo está en su sitio; el anterior no se pudo borrar"
                    + " (¿abierto en un visor?) y queda en " + apartado + ": bórralo cuando se cierre.";
            return Protocol.Result(inner);
        }

        // E_PENDING (0x8000000A, "el dato necesario ... no está disponible todavía"):
        // el mapa sigue dibujando. Visto el 2026-09-21 en ~4 de ~11 pases de la
        // regresión, siempre en export_jpg. El 2026-09-25 apareció el disparador
        // seguro: exportar justo después de cambiar la vista o las etiquetas (un
        // Refresh pendiente). Lo que sigue sin explicar es por qué a veces sale sin él.
        private const int EPending = unchecked((int)0x8000000A);

        /// <summary>Prefijo del error de E_PENDING. El servidor MCP lo reconoce y reintenta
        /// (el "busy: " NO lo reintenta: se lo devuelve al llamante, que decide); si cambia
        /// aquí, cambia en arcmap_mcp_server.py.</summary>
        internal const string Dibujando = "dibujando: ";

        internal static bool EsPendiente(Exception ex)
        {
            for (Exception e = ex; e != null; e = e.InnerException)
            {
                var com = e as System.Runtime.InteropServices.COMException;
                if (com != null && com.ErrorCode == EPending)
                    return true;
                if (e.HResult == EPending)
                    return true;
            }
            return false;
        }

        /// <summary>Temporal en la MISMA carpeta que el destino: así el movimiento
        /// final es un rename dentro del volumen (atómico y sin copiar gigas), y si
        /// la carpeta no admitiera escritura se vería al empezar, no al terminar.</summary>
        private static string TemporalJuntoA(string salida)
        {
            string carpeta = System.IO.Path.GetDirectoryName(salida) ?? "";
            string nombre = System.IO.Path.GetFileNameWithoutExtension(salida)
                + ".mcp-" + Guid.NewGuid().ToString("N").Substring(0, 8)
                + System.IO.Path.GetExtension(salida);
            return System.IO.Path.Combine(carpeta, nombre);
        }

        private static void Borrar(string ruta)
        {
            try { if (File.Exists(ruta)) File.Delete(ruta); }
            catch { }
        }

        /// <summary>Como Borrar, pero insiste un poco y dice si lo consiguió: para
        /// avisar del temporal que queda en vez de dejarlo huérfano en silencio.</summary>
        private static bool BorrarConReintentos(string ruta)
        {
            for (int intento = 0; intento < 4; intento++)
            {
                if (intento > 0)
                    System.Threading.Thread.Sleep(250 * intento);
                Borrar(ruta);
                if (!File.Exists(ruta))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Exporta la vista pedida (layout o data frame activo) a `salida`. Si esa
        /// vista no es la activa, cambia temporalmente y restaura al terminar.
        /// `anchoPx`/`altoPx` (solo PNG de vista) fuerzan el tamaño en píxeles; el
        /// que falte se deriva del aspect ratio del frame. Devuelve el aviso de
        /// cambio de vista, o null si no hubo cambio.
        /// </summary>
        private static string Exportar(IExport export, string salida, int dpi,
                                       bool quierenLayout, int anchoPx, int altoPx)
        {
            IApplication app = ArcSession.App();
            IMxDocument doc = ArcSession.Doc(app);

            bool layoutActivo = doc.ActiveView is IPageLayout;
            IActiveView original = doc.ActiveView;
            bool cambiada = false;
            string aviso = null;
            if (quierenLayout != layoutActivo)
            {
                doc.ActiveView = quierenLayout
                    ? (IActiveView)doc.PageLayout
                    : (IActiveView)doc.FocusMap;
                cambiada = true;
                aviso = "la vista activa era '" + (layoutActivo ? "layout" : "vista")
                        + "'; se cambió temporalmente a '" + (quierenLayout ? "layout" : "vista")
                        + "' para exportar y se restauró.";
            }

            try
            {
                IActiveView av = doc.ActiveView;
                export.ExportFileName = salida;
                export.Resolution = dpi;

                tagRECT frame = av.ExportFrame;
                double frameAncho = frame.right - frame.left;
                double frameAlto = frame.bottom - frame.top;
                double escala = dpi / ScreenDpi;
                int outAncho = (int)Math.Round(frameAncho * escala);
                int outAlto = (int)Math.Round(frameAlto * escala);
                if (anchoPx > 0 && altoPx > 0) { outAncho = anchoPx; outAlto = altoPx; }
                else if (anchoPx > 0) { outAncho = anchoPx; outAlto = (int)Math.Round(anchoPx * frameAlto / frameAncho); }
                else if (altoPx > 0) { outAlto = altoPx; outAncho = (int)Math.Round(altoPx * frameAncho / frameAlto); }

                var outRect = new tagRECT { left = 0, top = 0, right = outAncho, bottom = outAlto };
                IEnvelope pixelBounds = new EnvelopeClass();
                pixelBounds.PutCoords(0, 0, outRect.right, outRect.bottom);
                export.PixelBounds = pixelBounds;

                ITrackCancel cancel = new CancelTrackerClass();
                cancel.CancelOnKeyPress = true;
                cancel.CancelOnClick = false;

                int hdc = export.StartExporting();
                try
                {
                    av.Output(hdc, dpi, ref outRect, null, cancel);
                }
                finally
                {
                    export.FinishExporting();
                    export.Cleanup();
                }

                if (!cancel.Continue())
                {
                    // 'salida' aquí es el TEMPORAL (ver Exportado): borrarlo no toca
                    // el fichero de destino, que es justo lo que antes se perdía.
                    Borrar(salida);
                    throw new OperationCanceledException("Export cancelado por el usuario (ESC) en ArcMap.");
                }
            }
            finally
            {
                if (cambiada)
                {
                    doc.ActiveView = original;
                    doc.ActiveView.Refresh();
                }
            }
            return aviso;
        }
    }
}
