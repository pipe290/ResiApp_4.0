using System;
using System.Data.Entity;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Web.Mvc;
using ResiApp.Context;
using ResiApp.Models;
using ResiApp.Utils;

namespace ResiApp.Controllers
{
    [Authorize]
    [AuthorizeRole("Administrador")]
    public class ZonasController : Controller
    {
        private readonly ResiAppDBContext _db;

        public ZonasController(ResiAppDBContext db)
        {
            _db = db;
        }

        public async Task<ActionResult> Index()
        {
            return View(await _db.ZonasComunes.OrderBy(z => z.Nombre).ToListAsync());
        }

        public ActionResult Create()
        {
            return View(new ZonaComun { Activo = true });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Create(ZonaComun zona)
        {
            if (ModelState.IsValid)
            {
                zona.FechaCreacion = DateTime.Now;
                zona.UsuarioCreacion = SessionHelper.UserId.Value;
                _db.ZonasComunes.Add(zona);
                await _db.SaveChangesAsync();
                TempData["SuccessMessage"] = "Zona común creada exitosamente";
                return RedirectToAction("Index");
            }
            return View(zona);
        }

        public async Task<ActionResult> Edit(int? id)
        {
            if (id == null) return new HttpStatusCodeResult(HttpStatusCode.BadRequest);
            ZonaComun zona = await _db.ZonasComunes.FindAsync(id);
            if (zona == null) return HttpNotFound();
            return View(zona);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Edit(ZonaComun zona)
        {
            if (ModelState.IsValid)
            {
                zona.FechaModificacion = DateTime.Now;
                zona.UsuarioModificacion = SessionHelper.UserId.Value;
                _db.Entry(zona).State = EntityState.Modified;
                await _db.SaveChangesAsync();
                TempData["SuccessMessage"] = "Zona común actualizada exitosamente";
                return RedirectToAction("Index");
            }
            return View(zona);
        }

        public async Task<ActionResult> Delete(int? id)
        {
            if (id == null) return new HttpStatusCodeResult(HttpStatusCode.BadRequest);
            ZonaComun zona = await _db.ZonasComunes
                .Include(z => z.Reservas)
                .FirstOrDefaultAsync(z => z.IdZonaComun == id);
            if (zona == null) return HttpNotFound();
            return View(zona);
        }

        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> DeleteConfirmed(int id)
        {
            ZonaComun zona = await _db.ZonasComunes.FindAsync(id);
            _db.ZonasComunes.Remove(zona);
            await _db.SaveChangesAsync();
            TempData["SuccessMessage"] = "Zona común eliminada exitosamente";
            return RedirectToAction("Index");
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _db.Dispose();
            base.Dispose(disposing);
        }
    }
}
