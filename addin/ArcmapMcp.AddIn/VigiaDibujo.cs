using System;
using System.Collections.Generic;
using ESRI.ArcGIS.ArcMapUI;
using ESRI.ArcGIS.Carto;
using ESRI.ArcGIS.Display;

namespace ArcmapMcp.AddIn
{
    /// <summary>
    /// ¿Está ArcMap en mitad de un dibujado? Lo sabe por IDisplayEvents (DisplayStarted /
    /// DisplayFinished) de las pantallas del documento.
    ///
    /// Por qué importa: los comandos llegan al hilo de ArcMap por el Dispatcher de WPF, que se
    /// despacha con un mensaje de Windows, y ArcMap bombea mensajes MIENTRAS DIBUJA (para
    /// atender ESC). Así, un comando puede ejecutarse dentro de un dibujado a medias. Hipótesis
    /// del 2026-09-26 para la caída en MaplexAnnotation.dll (+0xD76B, puntero nulo, siempre
    /// redibujando el layout y siempre en ráfagas de cambios de la TOC): Maplex retiene la capa
    /// que el comando acaba de quitar.
    ///
    /// Se vigilan TODAS las pantallas del documento (la de la composición y la de cada data
    /// frame), no solo la de la vista activa. Hasta la 2.20.0 se enganchaba solo la activa, y al
    /// cambiar de vista la nueva se enganchaba tarde, con el contador a cero, aunque ya estuviera
    /// dibujando: el primer comando tras el cambio corría en pleno dibujado (N-11, reproducido el
    /// 2026-12-14: a 0,4 s de un dibujado de ~9 s). Enganchadas de antemano, el DisplayStarted de
    /// la vista nueva se cuenta desde el principio.
    ///
    /// Queda un hueco que no se puede cerrar desde aquí: un documento recién abierto se engancha
    /// en el primer comando, y si ya estaba dibujando ese primer dibujado no se ve. Tras
    /// `open_mxd` ese comando es el `get_arcmap_info` del sondeo, una lectura.
    ///
    /// Se engancha de forma perezosa desde cada comando (en el hilo de ArcMap).
    /// </summary>
    internal static class VigiaDibujo
    {
        private sealed class Pantalla
        {
            public IDisplayEvents_Event Eventos;
            public int Profundidad;
            public IDisplayEvents_DisplayStartedEventHandler AlEmpezar;
            public IDisplayEvents_DisplayFinishedEventHandler AlTerminar;
        }

        private static readonly List<Pantalla> _pantallas = new List<Pantalla>();

        public static bool Dibujando
        {
            get
            {
                foreach (Pantalla p in _pantallas)
                    if (p.Profundidad > 0)
                        return true;
                return false;
            }
        }

        public static int Profundidad
        {
            get
            {
                int n = 0;
                foreach (Pantalla p in _pantallas)
                    n += p.Profundidad;
                return n;
            }
        }

        /// <summary>Se suscribe a las pantallas del documento que aún no vigilaba y suelta las que
        /// ya no son suyas (otro documento, un data frame borrado). Best-effort: si falla, no hay
        /// vigía, pero el comando sigue.
        ///
        /// No compara el DOCUMENTO por referencia: `ArcSession.App()` crea un AppRef nuevo en
        /// cada llamada y el documento no llega como el mismo objeto .NET, así que esa comparación
        /// soltaba y reenganchaba las pantallas en cada comando, con los contadores a cero (el
        /// primer intento de la 2.20.1 dejó de esperar incluso en la vista activa). Las pantallas
        /// sí llegan como el mismo objeto (era lo que comparaba la 2.20.0, y funcionaba).</summary>
        public static void Asegurar()
        {
            try
            {
                IMxDocument doc = ArcmapMcp.AddIn.Handlers.ArcSession.Doc(ArcmapMcp.AddIn.Handlers.ArcSession.App());
                if (doc == null)
                    return;
                var vistas = new List<IActiveView>();
                if (doc.PageLayout != null)
                    vistas.Add((IActiveView)doc.PageLayout);
                IMaps mapas = doc.Maps;
                if (mapas != null)
                    for (int i = 0; i < mapas.Count; i++)
                    {
                        var vista = mapas.get_Item(i) as IActiveView;
                        if (vista != null)
                            vistas.Add(vista);
                    }
                if (doc.ActiveView != null)
                    vistas.Add(doc.ActiveView);
                var actuales = new List<IDisplayEvents_Event>();
                foreach (IActiveView vista in vistas)
                {
                    IDisplayEvents_Event eventos;
                    try { eventos = vista.ScreenDisplay as IDisplayEvents_Event; }
                    catch { continue; }
                    if (eventos != null && !actuales.Exists(e => ReferenceEquals(e, eventos)))
                        actuales.Add(eventos);
                }
                // Las que ya no están: soltarlas, o una que se quedó a medias (documento cerrado
                // mientras dibujaba) haría esperar 20 s a cada comando.
                for (int i = _pantallas.Count - 1; i >= 0; i--)
                {
                    Pantalla p = _pantallas[i];
                    if (!actuales.Exists(e => ReferenceEquals(e, p.Eventos)))
                    {
                        Desenganchar(p);
                        _pantallas.RemoveAt(i);
                    }
                }
                int nuevas = 0;
                foreach (IDisplayEvents_Event eventos in actuales)
                    if (Enganchar(eventos))
                        nuevas++;
                if (nuevas > 0)
                    Log.Info("VigiaDibujo: vigila " + nuevas + " pantalla(s) nueva(s); "
                             + _pantallas.Count + " en total");
            }
            catch (Exception ex)
            {
                Log.Info("VigiaDibujo: no se pudo enganchar a las vistas: " + ex.Message);
            }
        }

        private static bool Enganchar(IDisplayEvents_Event eventos)
        {
            foreach (Pantalla p in _pantallas)
                if (ReferenceEquals(p.Eventos, eventos))
                    return false;
            var nueva = new Pantalla { Eventos = eventos };
            nueva.AlEmpezar = delegate (IDisplay d) { nueva.Profundidad++; };
            nueva.AlTerminar = delegate (IDisplay d)
            {
                if (nueva.Profundidad > 0)
                    nueva.Profundidad--;
            };
            eventos.DisplayStarted += nueva.AlEmpezar;
            eventos.DisplayFinished += nueva.AlTerminar;
            _pantallas.Add(nueva);
            return true;
        }

        private static void Desenganchar(Pantalla p)
        {
            try
            {
                p.Eventos.DisplayStarted -= p.AlEmpezar;
                p.Eventos.DisplayFinished -= p.AlTerminar;
            }
            catch { /* la pantalla ya no existe */ }
        }
    }
}
