using System;
using System.Data.Entity;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Web.Mvc;
using ResiApp.Context;
using ResiApp.Models;
using ResiApp.Utils;
using iTextSharp.text;
using iTextSharp.text.pdf;
using System.IO;

namespace ResiApp.Controllers
{
    [Authorize]
    public class ReservasController : Controller
    {
        private readonly ResiAppDBContext _db;

        public ReservasController(ResiAppDBContext db)
        {
            _db = db;
        }

        public async Task<ActionResult> Index()
        {
            int userId = SessionHelper.UserId.Value;
            bool esAdmin = SessionHelper.Rol == "Administrador";

            var query = _db.Reservas
                .Include(r => r.Usuario)
                .Include(r => r.ZonaComun);

            var lista = esAdmin
                ? await query.OrderBy(r => r.Estado).ThenBy(r => r.FechaReserva).ToListAsync()
                : await query.Where(r => r.IdUsuario == userId).OrderByDescending(r => r.FechaCreacion).ToListAsync();

            return View(lista);
        }

        public async Task<ActionResult> Details(int? id)
        {
            if (id == null) return new HttpStatusCodeResult(HttpStatusCode.BadRequest);

            Reserva reserva = await _db.Reservas
                .Include(r => r.Usuario)
                .Include(r => r.ZonaComun)
                .FirstOrDefaultAsync(r => r.IdReserva == id);

            if (reserva == null) return HttpNotFound();
            return View(reserva);
        }

        public async Task<ActionResult> Create()
        {
            await CargarZonasViewBag();
            return View(new Reserva());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Create(Reserva reserva)
        {
            if (reserva.HoraFin <= reserva.HoraInicio)
                ModelState.AddModelError("HoraFin", "La hora de finalización debe ser posterior a la hora de inicio.");

            if (ModelState.IsValid)
            {
                bool conflicto = await HayConflicto(reserva.IdZonaComun, reserva.FechaReserva,
                                                     reserva.HoraInicio, reserva.HoraFin, null);
                if (conflicto)
                {
                    ModelState.AddModelError("", "La zona ya tiene una reserva aprobada que se cruza con el horario seleccionado. Elige otro horario o fecha.");
                    await CargarZonasViewBag(reserva.IdZonaComun);
                    return View(reserva);
                }

                int userId = SessionHelper.UserId.Value;
                reserva.IdUsuario      = userId;
                reserva.UsuarioCreacion = userId;
                reserva.FechaCreacion  = DateTime.Now;
                // Admin crea directamente aprobada; residente crea pendiente de aprobación
                reserva.Estado = SessionHelper.Rol == "Administrador" ? "Aprobada" : "Pendiente";

                _db.Reservas.Add(reserva);
                await _db.SaveChangesAsync();

                TempData["SuccessMessage"] = reserva.Estado == "Pendiente"
                    ? "Solicitud de reserva enviada. Está pendiente de aprobación por el administrador."
                    : "Reserva creada exitosamente.";
                return RedirectToAction("Index");
            }

            await CargarZonasViewBag(reserva.IdZonaComun);
            return View(reserva);
        }

        public async Task<ActionResult> Edit(int? id)
        {
            if (id == null) return new HttpStatusCodeResult(HttpStatusCode.BadRequest);

            Reserva reserva = await _db.Reservas.FindAsync(id);
            if (reserva == null) return HttpNotFound();

            // Residente solo puede editar sus propias reservas pendientes
            if (SessionHelper.Rol != "Administrador")
            {
                if (reserva.IdUsuario != SessionHelper.UserId.Value || reserva.Estado != "Pendiente")
                {
                    TempData["ErrorMessage"] = "Solo puedes editar tus solicitudes pendientes.";
                    return RedirectToAction("Index");
                }
            }

            await CargarZonasViewBag(reserva.IdZonaComun);
            return View(reserva);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Edit(Reserva reserva)
        {
            if (reserva.HoraFin <= reserva.HoraInicio)
                ModelState.AddModelError("HoraFin", "La hora de finalización debe ser posterior a la hora de inicio.");

            if (ModelState.IsValid)
            {
                // Residente no puede cambiar el estado
                if (SessionHelper.Rol != "Administrador")
                    reserva.Estado = "Pendiente";

                bool conflicto = await HayConflicto(reserva.IdZonaComun, reserva.FechaReserva,
                                                     reserva.HoraInicio, reserva.HoraFin, reserva.IdReserva);
                if (conflicto)
                {
                    ModelState.AddModelError("", "La zona ya tiene una reserva aprobada que se cruza con el horario seleccionado.");
                    await CargarZonasViewBag(reserva.IdZonaComun);
                    return View(reserva);
                }

                reserva.UsuarioModificacion = SessionHelper.UserId.Value;
                reserva.FechaModificacion   = DateTime.Now;
                _db.Entry(reserva).State    = EntityState.Modified;
                await _db.SaveChangesAsync();
                TempData["SuccessMessage"] = "Reserva actualizada exitosamente.";
                return RedirectToAction("Index");
            }

            await CargarZonasViewBag(reserva.IdZonaComun);
            return View(reserva);
        }

        [HttpPost]
        [AuthorizeRole("Administrador")]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Aprobar(int id)
        {
            Reserva reserva = await _db.Reservas.FindAsync(id);
            if (reserva == null) { TempData["ErrorMessage"] = "Reserva no encontrada."; return RedirectToAction("Index"); }

            bool conflicto = await HayConflicto(reserva.IdZonaComun, reserva.FechaReserva,
                                                  reserva.HoraInicio, reserva.HoraFin, reserva.IdReserva);
            if (conflicto)
            {
                TempData["ErrorMessage"] = "No se puede aprobar: la zona ya tiene una reserva aprobada en ese horario.";
                return RedirectToAction("Index");
            }

            reserva.Estado               = "Aprobada";
            reserva.UsuarioModificacion  = SessionHelper.UserId.Value;
            reserva.FechaModificacion    = DateTime.Now;
            _db.Entry(reserva).State     = EntityState.Modified;
            await _db.SaveChangesAsync();
            TempData["SuccessMessage"] = "Reserva aprobada exitosamente.";
            return RedirectToAction("Index");
        }

        [HttpPost]
        [AuthorizeRole("Administrador")]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Rechazar(int id)
        {
            Reserva reserva = await _db.Reservas.FindAsync(id);
            if (reserva == null) { TempData["ErrorMessage"] = "Reserva no encontrada."; return RedirectToAction("Index"); }

            reserva.Estado              = "Rechazada";
            reserva.UsuarioModificacion = SessionHelper.UserId.Value;
            reserva.FechaModificacion   = DateTime.Now;
            _db.Entry(reserva).State    = EntityState.Modified;
            await _db.SaveChangesAsync();
            TempData["SuccessMessage"] = "Reserva rechazada.";
            return RedirectToAction("Index");
        }

        public async Task<ActionResult> Delete(int? id)
        {
            if (id == null) return new HttpStatusCodeResult(HttpStatusCode.BadRequest);

            Reserva reserva = await _db.Reservas
                .Include(r => r.Usuario)
                .Include(r => r.ZonaComun)
                .FirstOrDefaultAsync(r => r.IdReserva == id);

            if (reserva == null) return HttpNotFound();
            return View(reserva);
        }

        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> DeleteConfirmed(int id)
        {
            Reserva reserva = await _db.Reservas.FindAsync(id);
            _db.Reservas.Remove(reserva);
            await _db.SaveChangesAsync();
            TempData["SuccessMessage"] = "Reserva eliminada exitosamente.";
            return RedirectToAction("Index");
        }

        // Solo compara contra reservas "Aprobadas" para detectar solapamiento real.
        private async Task<bool> HayConflicto(int idZonaComun, DateTime fecha, TimeSpan inicio, TimeSpan fin, int? excludeId)
        {
            return await _db.Reservas.AnyAsync(r =>
                r.IdZonaComun == idZonaComun &&
                r.Estado == "Aprobada" &&
                (excludeId == null || r.IdReserva != excludeId.Value) &&
                r.FechaReserva.Year  == fecha.Year  &&
                r.FechaReserva.Month == fecha.Month &&
                r.FechaReserva.Day   == fecha.Day   &&
                r.HoraInicio < fin &&
                r.HoraFin    > inicio);
        }

        private async Task CargarZonasViewBag(int? seleccionada = null)
        {
            var zonas = await _db.ZonasComunes
                .Where(z => z.Activo)
                .OrderBy(z => z.Nombre)
                .ToListAsync();

            ViewBag.IdZonaComun = new SelectList(zonas, "IdZonaComun", "Nombre", seleccionada);
            ViewBag.ZonasInfo   = zonas;
        }

        [AuthorizeRole("Administrador")]
        public ActionResult ExportarEventosPDF()
        {
            try
            {
                var reservas = _db.Reservas
                    .Include(x => x.Usuario)
                    .Include(x => x.ZonaComun)
                    .OrderBy(e => e.FechaReserva)
                    .ToList();
                var grupos = reservas
                    .GroupBy(e => new { e.FechaReserva.Year, e.FechaReserva.Month })
                    .OrderBy(g => g.Key.Year).ThenBy(g => g.Key.Month);

                var paginaRect = new iTextSharp.text.Rectangle(612f, 792f);
                var ms  = new MemoryStream();
                var doc = new iTextSharp.text.Document(paginaRect, 25f, 25f, 25f, 25f);
                var wrt = PdfWriter.GetInstance(doc, ms);
                wrt.CloseStream = false;
                doc.Open();

                var bfBold   = BaseFont.CreateFont(BaseFont.HELVETICA_BOLD, BaseFont.WINANSI, BaseFont.NOT_EMBEDDED);
                var bfNormal = BaseFont.CreateFont(BaseFont.HELVETICA,      BaseFont.WINANSI, BaseFont.NOT_EMBEDDED);
                var fTitulo  = new Font(bfBold,   16, Font.NORMAL);
                var fMes     = new Font(bfBold,   12, Font.NORMAL);
                var fHeader  = new Font(bfBold,    9, Font.NORMAL, BaseColor.WHITE);
                var fCelda   = new Font(bfNormal,  8, Font.NORMAL);

                var pTit = new Paragraph("Lista de Reservas por Mes", fTitulo);
                pTit.Alignment = Element.ALIGN_CENTER;
                doc.Add(pTit);
                doc.Add(new Paragraph(" "));

                var bgHdr = new BaseColor(37, 99, 235);
                var bgAlt = new BaseColor(239, 246, 255);

                if (!grupos.Any())
                {
                    var pVacio = new Paragraph("No hay reservas registradas.", fMes);
                    pVacio.Alignment = Element.ALIGN_CENTER;
                    doc.Add(pVacio);
                }
                else
                {
                    foreach (var grupo in grupos)
                    {
                        string mes = new DateTime(grupo.Key.Year, grupo.Key.Month, 1)
                            .ToString("MMMM yyyy", new System.Globalization.CultureInfo("es-ES")).ToUpper();
                        doc.Add(new Paragraph(mes, fMes));
                        doc.Add(new Paragraph(" "));

                        var tabla = new PdfPTable(8);
                        tabla.WidthPercentage = 100;

                        foreach (var h in new[] { "ID", "Zona", "Usuario", "Fecha", "Inicio", "Fin", "Invitados", "Estado" })
                        {
                            var c = new PdfPCell(new Phrase(h, fHeader));
                            c.BackgroundColor = bgHdr; c.HorizontalAlignment = Element.ALIGN_CENTER; c.Padding = 4f;
                            tabla.AddCell(c);
                        }

                        int i = 0;
                        foreach (var r in grupo)
                        {
                            var bg  = (i++ % 2 == 0) ? BaseColor.WHITE : bgAlt;
                            string usr  = r.Usuario  != null ? ((r.Usuario.Nombres  ?? "") + " " + (r.Usuario.Apellidos ?? "")).Trim() : "—";
                            string zona = r.ZonaComun?.Nombre ?? "—";
                            ResCelda(tabla, r.IdReserva.ToString(),               fCelda, bg);
                            ResCelda(tabla, zona,                                  fCelda, bg);
                            ResCelda(tabla, usr,                                   fCelda, bg);
                            ResCelda(tabla, r.FechaReserva.ToString("dd/MM/yyyy"), fCelda, bg);
                            ResCelda(tabla, r.HoraInicio.ToString(@"hh\:mm"),      fCelda, bg);
                            ResCelda(tabla, r.HoraFin.ToString(@"hh\:mm"),         fCelda, bg);
                            ResCelda(tabla, r.NumInvitados.ToString(),             fCelda, bg);
                            ResCelda(tabla, r.Estado ?? "—",                       fCelda, bg);
                        }
                        doc.Add(tabla);
                        doc.Add(new Paragraph(" "));
                    }
                }
                doc.Close();
                return File(ms.ToArray(), "application/pdf", "Reservas.pdf");
            }
            catch (Exception ex)
            {
                var inner = ex.InnerException?.Message ?? "";
                TempData["ErrorMessage"] = "Error al generar PDF: " + ex.Message
                    + (string.IsNullOrEmpty(inner) ? "" : " | " + inner);
                return RedirectToAction("Index");
            }
        }

        private static void ResCelda(PdfPTable t, string txt, Font f, BaseColor bg)
        {
            var c = new PdfPCell(new Phrase(txt ?? "", f));
            c.BackgroundColor = bg; c.Padding = 3f;
            t.AddCell(c);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _db.Dispose();
            base.Dispose(disposing);
        }
    }
}
