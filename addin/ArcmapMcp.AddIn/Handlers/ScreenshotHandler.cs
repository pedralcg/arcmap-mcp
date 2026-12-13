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
    /// get_canvas_screenshot — renderiza la vista (o el layout) a PNG y devuelve
    /// la imagen en base64; el servidor MCP la convierte en imagen inline
    /// (lee result.imagen_b64).
    /// El dibujado pasa por ITrackCancel (CancelTracker): ESC en ArcMap aborta
    /// un render largo sin matar el puente.
    /// </summary>
    internal static class ScreenshotHandler
    {
        private const double ScreenDpi = 96.0;

        public static JObject Run(JObject parameters)
        {
            string modo = ((string)parameters["modo"] ?? "vista").ToLowerInvariant();
            // Un modo desconocido se trataba como «vista» sin decir nada (C-12).
            if (modo != "vista" && modo != "layout")
                throw new ArgumentException("'modo' es 'vista' o 'layout'. Recibido: " + modo);
            // Con `(int)parameters["dpi"]` un JSON null reventaba con una
            // InvalidCastException cruda. El techo es más bajo que en los export a
            // propósito: esta imagen vuelve en base64 dentro de la respuesta JSON, y
            // por encima de 300 dpi son decenas de MB de texto por captura.
            int dpi = Parametros.LeerEntero(parameters["dpi"], "dpi", 96, 24, 300);

            IApplication app = ArcSession.App();
            IMxDocument doc = ArcSession.Doc(app);

            // IActiveView.Output solo dibuja con garantías la vista ACTIVA (la que
            // tiene ScreenDisplay); si piden la otra, se exporta la activa y se avisa.
            bool layoutActivo = doc.ActiveView is IPageLayout;
            bool quierenLayout = modo == "layout";
            string aviso = null;
            if (quierenLayout != layoutActivo)
            {
                aviso = "la vista solicitada ('" + modo + "') no es la activa; se exporta la vista activa ("
                        + (layoutActivo ? "layout" : "vista") + "). Cambia de vista en ArcMap para la otra.";
                modo = layoutActivo ? "layout" : "vista";
            }
            IActiveView av = doc.ActiveView;

            string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(),
                "arcmap_mcp_shot_" + Guid.NewGuid().ToString("N") + ".png");
            byte[] raw;
            try
            {
                IExport export = new ExportPNGClass();
                export.ExportFileName = tmp;
                export.Resolution = dpi;

                tagRECT frame = av.ExportFrame;
                double escala = dpi / ScreenDpi;
                var outRect = new tagRECT
                {
                    left = 0,
                    top = 0,
                    right = (int)Math.Round((frame.right - frame.left) * escala),
                    bottom = (int)Math.Round((frame.bottom - frame.top) * escala)
                };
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
                catch (Exception ex)
                {
                    // El mismo E_PENDING que en los export (ADR-007), visto aquí el
                    // 2026-09-26 en la regresión. Se devuelve con el prefijo y el
                    // servidor reintenta desde fuera, sin esperar en el hilo de ArcMap.
                    if (!ExportHandlers.EsPendiente(ex))
                        throw;
                    throw new InvalidOperationException(ExportHandlers.Dibujando
                        + "ArcMap aún está dibujando el mapa (E_PENDING, 0x8000000A): la captura no"
                        + " se ha hecho. El servidor MCP reintenta solo; si ves este mensaje es que el"
                        + " mapa no terminó de dibujar en su margen: espera y repite.", ex);
                }
                finally
                {
                    export.FinishExporting();
                    export.Cleanup();
                }

                if (!cancel.Continue())
                    throw new OperationCanceledException("Render cancelado por el usuario (ESC) en ArcMap.");

                raw = File.ReadAllBytes(tmp);
            }
            finally
            {
                try { File.Delete(tmp); } catch { }
            }

            var result = new JObject
            {
                ["modo"] = modo,
                ["dpi"] = dpi,
                ["bytes"] = raw.Length,
                ["imagen_b64"] = Convert.ToBase64String(raw)
            };
            if (aviso != null)
                result["aviso"] = aviso;
            return Protocol.Result(result);
        }
    }
}
