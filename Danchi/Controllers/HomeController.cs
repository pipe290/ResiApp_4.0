using System;
using System.Data.Entity;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Mvc;
using ResiApp.Context;
using ResiApp.Models;
using ResiApp.Utils;

namespace ResiApp.Controllers
{
    public class HomeController : Controller
    {
        private readonly ResiAppDBContext _db;

        public HomeController(ResiAppDBContext db)
        {
            _db = db;
        }

        [AuthorizeRole("Residente")]
        public async Task<ActionResult> UserView()
        {
            int userId = SessionHelper.UserId.Value;

            var usuario = await _db.Usuarios.FindAsync(userId);
            if (usuario == null) return HttpNotFound();

            var viewModel = new UsuarioDashboardViewModel
            {
                NombreCompleto = $"{usuario.Nombres} {usuario.Apellidos}",

                MensajesNoLeidos = await _db.Mensajes
                    .Where(m => m.IdReceptor == userId && !m.Leido)
                    .OrderByDescending(m => m.FechaEnvio)
                    .Take(5)
                    .ToListAsync(),

                MisReservas = await _db.Reservas
                    .Include(r => r.ZonaComun)
                    .Where(r => r.IdUsuario == userId)
                    .OrderByDescending(r => r.FechaCreacion)
                    .Take(5)
                    .ToListAsync(),

                ZonasDisponibles = await _db.ZonasComunes
                    .Where(z => z.Activo)
                    .OrderBy(z => z.Nombre)
                    .ToListAsync()
            };

            return View(viewModel);
        }

        [AuthorizeRole("Administrador")]
        public async Task<ActionResult> Index()
        {
            int userId = SessionHelper.UserId.Value;
            var cultura = new CultureInfo("es-ES");

            // Propietarios por Torre
            var propTorreList = await (
                from p in _db.Propietarios
                join a in _db.Aptos  on p.IdApto  equals a.IdApto
                join t in _db.Torres on a.IdTorre equals t.IdTorre
                group p by t.NombreTorre into g
                select new { Torre = g.Key, Cnt = g.Count() }
            ).ToListAsync();

            // Agrupaciones: primero proyecto a primitivos en SQL, luego mapeo a string en memoria
            var mensajesEnviadosRaw = await _db.Mensajes
                .Where(m => m.IdEmisor == userId)
                .GroupBy(m => m.FechaEnvio.Month)
                .Select(g => new { Mes = g.Key, Cnt = g.Count() })
                .ToListAsync();

            var mensajesRecibidosRaw = await _db.Mensajes
                .Where(m => m.IdReceptor == userId)
                .GroupBy(m => m.FechaEnvio.Month)
                .Select(g => new { Mes = g.Key, Cnt = g.Count() })
                .ToListAsync();

            var reservasRaw = await _db.Reservas
                .GroupBy(r => r.FechaReserva.Month)
                .Select(g => new { Mes = g.Key, Cnt = g.Count() })
                .ToListAsync();

            var eventosRaw = await _db.Eventos
                .GroupBy(e => e.FechaEvento.Month)
                .Select(g => new { Mes = g.Key, Cnt = g.Count() })
                .ToListAsync();

            var model = new DashboardViewModel
            {
                TotalTorres        = await _db.Torres.CountAsync(),
                TotalAptos         = await _db.Aptos.CountAsync(),
                TotalPropietarios  = await _db.Propietarios.CountAsync(),
                TotalUsuarios      = await _db.Usuarios.CountAsync(),
                ReservasPendientes = await _db.Reservas.CountAsync(r => r.Estado == "Pendiente"),

                PropietariosPorTorre = propTorreList
                    .Where(x => x.Torre != null)
                    .OrderBy(x => x.Torre)
                    .ToDictionary(x => x.Torre, x => x.Cnt),

                MensajesEnviadosPorMes  = mensajesEnviadosRaw
                    .ToDictionary(x => new DateTime(1, x.Mes, 1).ToString("MMMM", cultura).ToUpper(), x => x.Cnt),

                MensajesRecibidosPorMes = mensajesRecibidosRaw
                    .ToDictionary(x => new DateTime(1, x.Mes, 1).ToString("MMMM", cultura).ToUpper(), x => x.Cnt),

                ReservasPorMes = reservasRaw
                    .ToDictionary(x => new DateTime(1, x.Mes, 1).ToString("MMMM", cultura).ToUpper(), x => x.Cnt),

                EventosPorMes = eventosRaw
                    .ToDictionary(x => new DateTime(1, x.Mes, 1).ToString("MMMM", cultura).ToUpper(), x => x.Cnt)
            };

            return View(model);
        }

        public ActionResult Inicio() => View();
    }
}
