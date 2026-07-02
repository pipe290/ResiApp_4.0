using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Entity;
using System.Linq;
using System.Threading.Tasks;
using System.Net;
using System.Web;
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
    public class EventosController : Controller
    {
        private readonly ResiAppDBContext _db;

        public EventosController(ResiAppDBContext db)
        {
            _db = db;
        }

        [AuthorizeRole("Residente")]
        public async Task<ActionResult> EventoView()
        {
            return View(await _db.Eventos.Where(x => x.Estado == true).ToListAsync());
        }

        [AuthorizeRole("Administrador")]
        public async Task<ActionResult> Index()
        {
            return View(await _db.Eventos.ToListAsync());
        }

        [AuthorizeRole("Administrador")]
        public ActionResult Create()
        {
            return View(new Evento()); // ← CAMBIO APLICADO
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Create(Evento evento)
        {
            if (ModelState.IsValid)
            {
                evento.UsuarioCreacion = SessionHelper.UserId.Value;
                _db.Eventos.Add(evento);
                await _db.SaveChangesAsync();
                TempData["SuccessMessage"] = "Evento guardado exitosamente";
                return RedirectToAction("Index");
            }
            return View(evento);
        }

        [AuthorizeRole("Administrador")]
        public async Task<ActionResult> Edit(int? id)
        {
            if (id == null)
                return new HttpStatusCodeResult(HttpStatusCode.BadRequest);

            Evento evento = await _db.Eventos.FindAsync(id);
            if (evento == null)
                return HttpNotFound();

            return View(evento);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Edit(Evento evento)
        {
            if (ModelState.IsValid)
            {
                evento.UsuarioModificacion = SessionHelper.UserId.Value;
                evento.FechaModificacion = DateTime.Now;
                _db.Entry(evento).State = EntityState.Modified;
                await _db.SaveChangesAsync();
                TempData["SuccessMessage"] = "Evento actualizado exitosamente";
                return RedirectToAction("Index");
            }
            return View(evento);
        }

        [AuthorizeRole("Administrador")]
        public async Task<ActionResult> Delete(int? id)
        {
            if (id == null)
                return new HttpStatusCodeResult(HttpStatusCode.BadRequest);

            Evento evento = await _db.Eventos.FindAsync(id);
            if (evento == null)
                return HttpNotFound();

            return View(evento);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Delete(int id)
        {
            Evento evento = await _db.Eventos.FindAsync(id);
            _db.Eventos.Remove(evento);
            await _db.SaveChangesAsync();
            TempData["SuccessMessage"] = "Evento eliminado exitosamente";
            return RedirectToAction("Index");
        }

        [AuthorizeRole("Administrador")]
        public ActionResult ExportarEventosPDF()
        {
            try
            {
                var eventos = _db.Eventos.OrderBy(e => e.FechaEvento).ToList();
                var grupos  = eventos
                    .GroupBy(e => new { e.FechaEvento.Year, e.FechaEvento.Month })
                    .OrderBy(g => g.Key.Year).ThenBy(g => g.Key.Month);

                // Letter vertical: 612 x 792 puntos
                var paginaRect = new iTextSharp.text.Rectangle(612f, 792f);
                var ms   = new MemoryStream();
                var doc  = new iTextSharp.text.Document(paginaRect, 25f, 25f, 25f, 25f);
                var wrt  = PdfWriter.GetInstance(doc, ms);
                wrt.CloseStream = false;
                doc.Open();

                var bfBold   = BaseFont.CreateFont(BaseFont.HELVETICA_BOLD, BaseFont.WINANSI, BaseFont.NOT_EMBEDDED);
                var bfNormal = BaseFont.CreateFont(BaseFont.HELVETICA,      BaseFont.WINANSI, BaseFont.NOT_EMBEDDED);
                var fTitulo  = new Font(bfBold,   16, Font.NORMAL);
                var fMes     = new Font(bfBold,   12, Font.NORMAL);
                var fHeader  = new Font(bfBold,    9, Font.NORMAL, BaseColor.WHITE);
                var fCelda   = new Font(bfNormal,  8, Font.NORMAL);

                var pTitulo = new Paragraph("Lista de Eventos por Mes", fTitulo);
                pTitulo.Alignment = Element.ALIGN_CENTER;
                doc.Add(pTitulo);
                doc.Add(new Paragraph(" "));

                var bgHdr = new BaseColor(5, 150, 105);
                var bgAlt = new BaseColor(240, 253, 244);

                if (!grupos.Any())
                {
                    var pVacio = new Paragraph("No hay eventos registrados.", fMes);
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

                        var tabla = new PdfPTable(7);
                        tabla.WidthPercentage = 100;

                        foreach (var h in new[] { "Titulo", "Descripcion", "Fecha", "Hora Inicio", "Hora Fin", "Lugar", "Estado" })
                        {
                            var c = new PdfPCell(new Phrase(h, fHeader));
                            c.BackgroundColor     = bgHdr;
                            c.HorizontalAlignment = Element.ALIGN_CENTER;
                            c.Padding             = 4f;
                            tabla.AddCell(c);
                        }

                        int i = 0;
                        foreach (var ev in grupo)
                        {
                            var bg = (i++ % 2 == 0) ? BaseColor.WHITE : bgAlt;
                            EvtCelda(tabla, ev.Titulo      ?? "", fCelda, bg);
                            EvtCelda(tabla, ev.Descripcion ?? "", fCelda, bg);
                            EvtCelda(tabla, ev.FechaEvento.ToString("dd/MM/yyyy"),    fCelda, bg);
                            EvtCelda(tabla, ev.HoraInicio.ToString(@"hh\:mm"),        fCelda, bg);
                            EvtCelda(tabla, ev.HoraFin.ToString(@"hh\:mm"),           fCelda, bg);
                            EvtCelda(tabla, ev.Lugar       ?? "", fCelda, bg);
                            EvtCelda(tabla, ev.Estado ? "Activo" : "Inactivo",        fCelda, bg);
                        }

                        doc.Add(tabla);
                        doc.Add(new Paragraph(" "));
                    }
                }

                doc.Close();
                return File(ms.ToArray(), "application/pdf", "Eventos.pdf");
            }
            catch (Exception ex)
            {
                var inner = ex.InnerException?.Message ?? "";
                TempData["ErrorMessage"] = "Error al generar PDF: " + ex.Message
                    + (string.IsNullOrEmpty(inner) ? "" : " | " + inner);
                return RedirectToAction("Index");
            }
        }

        private static void EvtCelda(PdfPTable t, string txt, Font f, BaseColor bg)
        {
            var c = new PdfPCell(new Phrase(txt ?? "", f));
            c.BackgroundColor = bg;
            c.Padding         = 3f;
            t.AddCell(c);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _db.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}