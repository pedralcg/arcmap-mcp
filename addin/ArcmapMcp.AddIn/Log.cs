using System;
using System.IO;

namespace ArcmapMcp.AddIn
{
    /// <summary>
    /// Log a fichero: sin Visual Studio no hay debugger — el log ES el debugger.
    /// </summary>
    internal static class Log
    {
        private static readonly object _lock = new object();
        private static readonly string _path = InitPath();

        public static string PathInfo
        {
            get { return _path; }
        }

        private static string InitPath()
        {
            try
            {
                const string dir = @"C:\MCP_Logs";
                if (!Directory.Exists(dir))
                {
                    // Creada aquí heredaría «Usuarios autentificados: Modificar» de C:\, y el
                    // log lleva rutas de .mxd (S-06, revisión 2026-12-09): solo esta cuenta,
                    // administradores y SYSTEM. Si ya existe no se toca (el instalador la
                    // restringe al instalar).
                    var acl = new System.Security.AccessControl.DirectorySecurity();
                    acl.SetAccessRuleProtection(true, false);
                    var herencia = System.Security.AccessControl.InheritanceFlags.ContainerInherit
                        | System.Security.AccessControl.InheritanceFlags.ObjectInherit;
                    foreach (var sid in new System.Security.Principal.SecurityIdentifier[]
                    {
                        System.Security.Principal.WindowsIdentity.GetCurrent().User,
                        new System.Security.Principal.SecurityIdentifier("S-1-5-32-544"),
                        new System.Security.Principal.SecurityIdentifier("S-1-5-18")
                    })
                        acl.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(sid,
                            System.Security.AccessControl.FileSystemRights.FullControl, herencia,
                            System.Security.AccessControl.PropagationFlags.None,
                            System.Security.AccessControl.AccessControlType.Allow));
                    Directory.CreateDirectory(dir, acl);
                }
                return dir + @"\arcmap-mcp.log";
            }
            catch
            {
                return Path.Combine(Path.GetTempPath(), "arcmap-mcp.log");
            }
        }

        public static void Info(string msg)
        {
            WriteLine("INFO ", msg);
        }

        /// <summary>Algo que no ha ido como se quería pero es un caso previsto (el
        /// puerto lo tiene otro ArcMap). No suma al contador de errores del botón
        /// "Estado" ni lleva traza: con ellos, 260 de 1.483 [ERROR] del log eran esto
        /// y tapaban los fallos de verdad (revisión del 2026-09-25).</summary>
        public static void Warn(string msg)
        {
            WriteLine("WARN ", msg);
        }

        public static void Error(string msg, Exception ex = null)
        {
            Estadisticas.RegistrarError(); // el contador que ve el botón "Estado"
            WriteLine("ERROR", ex == null ? msg : msg + " :: " + ex);
        }

        // Tope antes de rotar. El log recoge cada comando y el stdout entero de cada
        // runner arcpy, así que crecía sin techo ni rotación: un fichero de cientos de MB
        // en C:\ que nadie mira y que ya no se puede abrir para diagnosticar nada, que es
        // justo para lo que existe.
        private const long MaxBytes = 5L * 1024 * 1024;

        private static void WriteLine(string level, string msg)
        {
            try
            {
                lock (_lock)
                {
                    RotarSiHaceFalta();
                    File.AppendAllText(_path,
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")
                        + " [" + level + "] " + msg + Environment.NewLine);
                }
            }
            catch
            {
                // El log jamás tira ArcMap.
            }
        }

        /// <summary>
        /// Una sola generación: al pasar de MaxBytes, el log actual pasa a ser `.1` y se
        /// empieza uno limpio. Dos ficheros son suficientes para diagnosticar y acotan el
        /// gasto en disco a 10 MB, que es la mitad del problema que se está arreglando.
        ///
        /// Se llama dentro del lock, con lo que dos threads de este proceso no pueden
        /// rotar a la vez. Entre PROCESOS no hay lock que valga —dos ArcMap escriben el
        /// mismo fichero—, pero eso solo significa que un Move puede fallar porque el otro
        /// lo tiene abierto: se traga y se rota en la siguiente línea. AppendAllText ya
        /// abre y cierra en cada llamada, así que el stat de aquí no es lo caro.
        /// </summary>
        private static void RotarSiHaceFalta()
        {
            try
            {
                var fi = new FileInfo(_path);
                if (!fi.Exists || fi.Length < MaxBytes) return;
                string previo = _path + ".1";
                if (File.Exists(previo)) File.Delete(previo);
                File.Move(_path, previo);
            }
            catch
            {
                // Rotar es mantenimiento: si falla, se sigue escribiendo en el de siempre.
            }
        }
    }
}
