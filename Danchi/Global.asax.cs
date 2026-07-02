using System;
using System.IO;
using System.Reflection;
using System.Web;
using System.Web.Mvc;
using System.Web.Optimization;
using System.Web.Routing;

namespace ResiApp
{
    public class MvcApplication : System.Web.HttpApplication
    {
        protected void Application_Start()
        {
            // iTextSharp referencia "BouncyCastle.Crypto" (nombre antiguo del assembly).
            // El proyecto usa "BouncyCastle.Cryptography" (nombre nuevo, mismos tipos).
            // El handler se registra como metodo separado para aislar cualquier
            // excepcion que pueda ocurrir durante etapas tempranas del inicio.
            AppDomain.CurrentDomain.AssemblyResolve += BouncyCastleRedirect;

            // Aplicar migraciones de esquema pendientes al iniciar la aplicación.
            // El inicializador es idempotente: usa IF NOT EXISTS en cada paso.
            System.Data.Entity.Database.SetInitializer(
                new ResiApp.Context.ResiAppDbInitializer());

            AreaRegistration.RegisterAllAreas();
            FilterConfig.RegisterGlobalFilters(GlobalFilters.Filters);
            RouteConfig.RegisterRoutes(RouteTable.Routes);
            BundleConfig.RegisterBundles(BundleTable.Bundles);
        }

        // Handler separado (no lambda) para facilitar depuracion y evitar
        // que closures capturen variables que puedan ser nulas en inicio temprano.
        private static Assembly BouncyCastleRedirect(object sender, ResolveEventArgs args)
        {
            try
            {
                if (args == null || string.IsNullOrEmpty(args.Name)) return null;

                var nombre = new AssemblyName(args.Name).Name;
                if (nombre != "BouncyCastle.Crypto") return null;

                // Estrategia 1: ya cargado en el AppDomain — devolver sin recargar
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    try
                    {
                        if (asm.GetName().Name == "BouncyCastle.Cryptography")
                            return asm;
                    }
                    catch { }
                }

                // Estrategia 2: carga fisica desde bin\ (independiente del GAC)
                var baseDir = AppDomain.CurrentDomain.BaseDirectory;
                if (!string.IsNullOrEmpty(baseDir))
                {
                    var ruta = Path.Combine(baseDir, "bin", "BouncyCastle.Cryptography.dll");
                    if (File.Exists(ruta))
                        return Assembly.LoadFrom(ruta);
                }

                // Estrategia 3: carga por nombre via probing paths del dominio
                try { return Assembly.Load("BouncyCastle.Cryptography"); } catch { }

                return null;
            }
            catch
            {
                // Nunca propagar excepciones desde AssemblyResolve
                return null;
            }
        }

        protected void Application_BeginRequest(object sender, EventArgs e)
        {
            // HttpContext.Current puede ser null para ciertos requests de IIS (assets estaticos)
            if (HttpContext.Current?.Response != null)
                HttpContext.Current.Response.HeaderEncoding = System.Text.Encoding.UTF8;
        }
    }
}
