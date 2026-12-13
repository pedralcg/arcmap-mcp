using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using ESRI.ArcGIS.Carto;
using ESRI.ArcGIS.Geometry;
using Newtonsoft.Json.Linq;

namespace ArcmapMcp.AddIn.Handlers
{
    /// <summary>
    /// extract_picture — guarda a PNG la imagen de un elemento de imagen del layout, sobre todo la
    /// INCRUSTADA, que no tiene fichero de origen: el logo del cajetín de un plano, o una firma
    /// cuya ruta ya no existe. Antes había que recortarla de un export a 300 ppp, con pérdida y
    /// arrastrando lo que hubiera alrededor (traslado de un plano a QGIS, 2026-11-26).
    ///
    /// Se lee de IPictureElement3.Handle: el HBITMAP que ArcMap tiene ya decodificado, a su
    /// tamaño en píxeles. Medido con un arnés sobre un .mxd real (2026-11-27): ArcMap guarda la
    /// imagen incrustada como un BMP de 24 bits dentro del documento, y ese BMP y el HBITMAP
    /// coinciden píxel a píxel (0 distintos en 234×136 y en 992×544). Buscar el BMP en los bytes
    /// persistidos del elemento daba lo mismo con más riesgo: dentro de sus píxeles aparecen
    /// firmas JPG de mentira.
    ///
    /// Consecuencia que hay que decir en la respuesta: una imagen incrustada NO conserva la
    /// transparencia, aunque el original fuera un PNG con alfa. No se pierde al extraer; se perdió
    /// al incrustarla.
    /// </summary>
    internal static class ImagenHandlers
    {
        public static JObject ExtractPicture(JObject parameters)
        {
            string ruta = Parametros.RutaDeSalida(parameters["ruta"], "ruta", new[] { ".png" });
            bool sobrescribir = Parametros.LeerBool(parameters["sobrescribir"], "sobrescribir", false);
            string nombre = Parametros.Dado(parameters["nombre"]) ? (string)parameters["nombre"] : null;
            double[] region = LayoutHandlers.LeerRecuadro(parameters["region"], "region");

            Documento doc = Documento.Actual();
            IGraphicsContainer gc = (IGraphicsContainer)doc.PageLayout;
            List<LayoutHandlers.ElementoLayout> imagenes = LayoutHandlers.Elementos(gc)
                .Where(e => e.Elemento is IPictureElement).ToList();
            if (imagenes.Count == 0)
                throw new ArgumentException("El layout no tiene ningún elemento de imagen.");

            List<LayoutHandlers.ElementoLayout> candidatas = imagenes;
            if (nombre != null)
                candidatas = candidatas.Where(e => string.Equals(e.Nombre, nombre, StringComparison.OrdinalIgnoreCase))
                                       .ToList();
            if (region != null)
                candidatas = candidatas.Where(e => CentroDentro(e.Elemento, region)).ToList();

            LayoutHandlers.ElementoLayout elegida = Elegir(candidatas, imagenes, parameters, nombre, region);
            IPictureElement pe = (IPictureElement)elegida.Elemento;
            IPictureElement2 pe2 = pe as IPictureElement2;
            IPictureElement3 pe3 = pe as IPictureElement3;
            if (pe3 == null)
                throw new InvalidOperationException("Este elemento de imagen no expone su mapa de bits (IPictureElement3).");
            if (pe2 != null && pe2.IsVector)
                throw new ArgumentException("La imagen es VECTORIAL (EMF): esta tool solo saca imágenes ráster. "
                    + Describir(elegida));
            int handle = pe3.Handle;
            if (handle == 0)
                throw new InvalidOperationException("ArcMap no tiene cargada la imagen (handle vacío): si es enlazada,"
                    + " su fichero de origen no se encuentra. " + Describir(elegida));

            bool existia = Parametros.ComprobarSobrescritura(ruta, sobrescribir, "sobrescribir");
            int ancho, alto;
            string temporal = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(ruta),
                "~" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".png");
            try
            {
                // FromHbitmap COPIA el mapa de bits: el handle sigue siendo del elemento y no se libera.
                using (Bitmap bmp = Image.FromHbitmap(new IntPtr(handle)))
                {
                    ancho = bmp.Width;
                    alto = bmp.Height;
                    // FromHbitmap da 32 bpp sin alfa real (el byte alto va a 0): a 24 bits, que es lo
                    // que hay, y no un PNG que algún visor pinte transparente entero.
                    using (Bitmap rgb = bmp.Clone(new Rectangle(0, 0, ancho, alto), PixelFormat.Format24bppRgb))
                        rgb.Save(temporal, ImageFormat.Png);
                }
                // Se reabre antes de dejarlo en su sitio: el criterio es que el fichero se lea con las
                // dimensiones del original.
                using (var leido = new Bitmap(temporal))
                {
                    if (leido.Width != ancho || leido.Height != alto)
                        throw new InvalidOperationException("El PNG escrito se reabre con " + leido.Width + "×"
                            + leido.Height + " px y la imagen tiene " + ancho + "×" + alto + ".");
                }
                if (File.Exists(ruta))
                    File.Delete(ruta);
                File.Move(temporal, ruta);
            }
            finally
            {
                if (File.Exists(temporal))
                    try { File.Delete(temporal); } catch { }
            }

            var r = Ficha(elegida);
            r["ruta"] = ruta;
            r["ancho_px"] = ancho;
            r["alto_px"] = alto;
            r["sobrescrito"] = existia;
            if (pe.SavePictureInDocument)
                r["aviso"] = "Imagen incrustada: ArcMap la guarda como BMP de 24 bits, sin transparencia, aunque el"
                    + " original fuera un PNG con alfa. El fondo sale opaco.";
            else
                // Enlazada también sale opaca: se extrae lo que dibuja ArcMap, no el fichero (H-15).
                r["aviso"] = "Imagen enlazada: se extrae como la dibuja ArcMap, opaca aunque el fichero enlazado"
                    + " tenga transparencia. Si la necesitas, copia el original de 'fuente'.";
            return Protocol.Result(r);
        }

        private static LayoutHandlers.ElementoLayout Elegir(List<LayoutHandlers.ElementoLayout> candidatas,
            List<LayoutHandlers.ElementoLayout> todas, JObject parameters, string nombre, double[] region)
        {
            if (candidatas.Count == 0)
                throw new ArgumentException("Ninguna imagen del layout"
                    + (nombre != null ? " se llama '" + nombre + "'" : "")
                    + (nombre != null && region != null ? " ni" : "")
                    + (region != null ? " tiene el centro en la región indicada" : "")
                    + ". Imágenes: " + Lista(todas));
            if (candidatas.Count == 1)
                return candidatas[0];
            if (Parametros.Dado(parameters["indice"]))
            {
                int i = Parametros.LeerEntero(parameters["indice"], "indice", 1, 1, candidatas.Count);
                return candidatas[i - 1];
            }
            throw new ArgumentException("Hay " + candidatas.Count + " imágenes" + (nombre == null && region == null
                ? " en el layout" : " que casan") + " y no se elige por ti. Indica 'nombre', 'region'"
                + " ([xmin, ymin, xmax, ymax] en unidades de página) o 'indice' con el número de esta lista: "
                + Lista(candidatas));
        }

        private static string Lista(List<LayoutHandlers.ElementoLayout> imagenes)
        {
            int n = 0;
            return string.Join(" | ", imagenes.Select(e => "[" + (++n) + "] " + Describir(e)));
        }

        private static string Describir(LayoutHandlers.ElementoLayout e)
        {
            IPictureElement pe = (IPictureElement)e.Elemento;
            IEnvelope env = e.Elemento.Geometry.Envelope;
            string fuente = Fuente(pe);
            return (string.IsNullOrEmpty(e.Nombre) ? "(sin nombre)" : "'" + e.Nombre + "'")
                + (pe.SavePictureInDocument ? " incrustada" : " enlazada")
                + (string.IsNullOrEmpty(fuente) ? "" : " a " + fuente)
                + " centro " + Num((env.XMin + env.XMax) / 2) + ", " + Num((env.YMin + env.YMax) / 2)
                + (string.IsNullOrEmpty(e.Grupo) ? "" : " (grupo " + e.Grupo + ")");
        }

        private static JObject Ficha(LayoutHandlers.ElementoLayout e)
        {
            IPictureElement pe = (IPictureElement)e.Elemento;
            IEnvelope env = e.Elemento.Geometry.Envelope;
            string fuente = Fuente(pe);
            var r = new JObject
            {
                ["nombre"] = e.Nombre,
                ["grupo"] = e.Grupo,
                ["incrustada"] = pe.SavePictureInDocument,
                ["caja"] = new JArray(Num(env.XMin), Num(env.YMin), Num(env.XMax), Num(env.YMax)),
            };
            // La ruta de origen se guarda también en las incrustadas (es la que tenía al importarla), y
            // puede no existir ya: se dice, porque es justo el caso que motiva la tool.
            if (!string.IsNullOrEmpty(fuente))
            {
                r["fuente"] = fuente;
                r["fuente_existe"] = File.Exists(fuente);
            }
            return r;
        }

        private static string Fuente(IPictureElement pe)
        {
            IPictureElement4 pe4 = pe as IPictureElement4;
            if (pe4 == null)
                return null;
            try { return pe4.Path; }
            catch { return null; }
        }

        /// <summary>Por la geometría del elemento, que en una imagen es su marco: a diferencia de un
        /// texto, no hace falta pantalla para medirla, así que vale igual en disco.</summary>
        private static bool CentroDentro(IElement el, double[] r)
        {
            IEnvelope e = el.Geometry.Envelope;
            double cx = (e.XMin + e.XMax) / 2, cy = (e.YMin + e.YMax) / 2;
            return cx >= r[0] && cx <= r[2] && cy >= r[1] && cy <= r[3];
        }

        private static double Num(double v)
        {
            return Math.Round(v, 3);
        }
    }
}
