using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data.Entity;
using System.Linq;
using System.Net;
using System.Net.Mail;
using System.Text;
using System.Threading.Tasks;
using System.Web;
using System.Web.Mvc;
using System.Web.Security;
using ClosedXML.Excel;
using System.IO;
using ResiApp.Context;
using ResiApp.Models;
using ResiApp.Security;
using ResiApp.Services;
using ResiApp.Utils;

namespace ResiApp.Controllers
{
    [Authorize]
    public class AccountController : Controller
    {
        private readonly ResiAppDBContext _db;
        private readonly IPasswordEncripter _passwordEncripter;
        private readonly IAuthorizationService _authService;

        public AccountController(ResiAppDBContext db,
            IPasswordEncripter passwordEncripter,
            IAuthorizationService authService)
        {
            _db = db;
            _passwordEncripter = passwordEncripter;
            _authService = authService;
        }

        // ── Usuarios ───────────────────────────────────────────────────────────

        [AuthorizeRole("Administrador")]
        public async Task<ActionResult> Index(string buscar = "", string rol = "")
        {
            var query = _db.Usuarios.Include(u => u.Rol).AsQueryable();

            if (!string.IsNullOrEmpty(buscar))
                query = query.Where(u => u.Nombres.Contains(buscar) || u.Apellidos.Contains(buscar) || u.Correo.Contains(buscar));

            if (!string.IsNullOrEmpty(rol))
                query = query.Where(u => u.Rol.DescripcionRol == rol);

            ViewBag.Buscar = buscar;
            ViewBag.RolFiltro = rol;
            ViewBag.TotalUsuarios = await query.CountAsync();

            // Cargar propietarios para mostrar torre/apto de residentes
            var propietarios = await _db.Propietarios
                .Include(p => p.Apto)
                .Include(p => p.Apto.Torre)
                .ToListAsync();
            ViewBag.Propietarios = propietarios;

            return View(await query.OrderBy(u => u.Nombres).ToListAsync());
        }

        // ── Login / Logout ─────────────────────────────────────────────────────

        [AllowAnonymous]
        public ActionResult Login()
        {
            return View(new Login());
        }

        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public ActionResult Login(Login model)
        {
            if (!ModelState.IsValid)
                return View(model);

            Usuario usuario;
            var result = _authService.Auth(model.Email, model.Password, out usuario);

            switch (result)
            {
                case AuthResults.Success:
                    CookieUpdate(usuario);
                    return SessionHelper.Rol == "Administrador"
                        ? RedirectToAction("Index", "Home")
                        : RedirectToAction("UserView", "Home");

                case AuthResults.PasswordNotMatch:
                    ModelState.AddModelError("", "La contraseña es incorrecta.");
                    return View(model);

                case AuthResults.NotExists:
                    ModelState.AddModelError("", "El usuario no existe.");
                    return View(model);

                default:
                    ModelState.AddModelError("", "Error de autenticación.");
                    return View(model);
            }
        }

        private void CookieUpdate(Usuario usuario)
        {
            var ticket = new FormsAuthenticationTicket(
                2,
                usuario.Correo,
                DateTime.Now,
                DateTime.Now.AddMinutes(FormsAuthentication.Timeout.TotalMinutes),
                false,
                usuario.Rol.DescripcionRol);

            var encrypted = FormsAuthentication.Encrypt(ticket);
            Response.Cookies.Add(new HttpCookie(FormsAuthentication.FormsCookieName, encrypted));

            SessionHelper.NombreCompleto = usuario.Nombres + " " + usuario.Apellidos;
            SessionHelper.UserName = usuario.Correo;
            SessionHelper.Rol = usuario.Rol.DescripcionRol;
            SessionHelper.UserId = usuario.IdUsuario;
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult LogOff()
        {
            Session.RemoveAll();
            Session.Clear();
            FormsAuthentication.SignOut();
            return RedirectToAction("Inicio", "Home");
        }

        [AllowAnonymous]
        [HttpGet]
        public ActionResult AutoLogout()
        {
            Session.RemoveAll();
            Session.Clear();
            FormsAuthentication.SignOut();
            return RedirectToAction("Login", "Account");
        }

        // ── Recuperación de contraseña ─────────────────────────────────────────

        [AllowAnonymous]
        [HttpGet]
        public ActionResult OlvideContrasena() => View();

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> OlvideContrasena(string correo)
        {
            if (string.IsNullOrWhiteSpace(correo))
            {
                ViewBag.Error = "Ingresa tu correo electrónico.";
                return View();
            }

            var usuario = await _db.Usuarios.FirstOrDefaultAsync(u => u.Correo == correo);
            if (usuario != null)
            {
                // Invalidar tokens anteriores no usados
                var anteriores = await _db.TokensRecuperacion
                    .Where(t => t.IdUsuario == usuario.IdUsuario && !t.Usado)
                    .ToListAsync();
                anteriores.ForEach(t => t.Usado = true);

                // Generar token criptográficamente seguro
                var bytes = new byte[32];
                using (var rng = new System.Security.Cryptography.RNGCryptoServiceProvider())
                    rng.GetBytes(bytes);

                string tokenStr = Convert.ToBase64String(bytes)
                    .Replace("+", "-").Replace("/", "_").Replace("=", "");

                _db.TokensRecuperacion.Add(new TokenRecuperacion
                {
                    IdUsuario = usuario.IdUsuario,
                    Token = tokenStr,
                    FechaExpiracion = DateTime.Now.AddMinutes(30),
                    Usado = false
                });
                await _db.SaveChangesAsync();

                string enlace = Url.Action("ResetearContrasena", "Account",
                    new { token = tokenStr }, Request.Url.Scheme);

                string errorSmtp;
                bool exito = EnviarCorreoRecuperacion(
                    usuario.Correo, usuario.Nombres, enlace, out errorSmtp);

#if DEBUG
                if (!exito && !string.IsNullOrEmpty(errorSmtp))
                {
                    ViewBag.ErrorSmtp = errorSmtp;
                    return View();
                }
#endif
            }

            ViewBag.Enviado = true;
            return View();
        }

        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult> ResetearContrasena(string token)
        {
            if (string.IsNullOrEmpty(token))
                return RedirectToAction("Login");

            var t = await _db.TokensRecuperacion.FirstOrDefaultAsync(x =>
                x.Token == token && !x.Usado && x.FechaExpiracion > DateTime.Now);

            if (t == null)
            {
                TempData["TokenInvalido"] = true;
                return RedirectToAction("Login");
            }

            return View(new ResetContrasenaViewModel { Token = token });
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> ResetearContrasena(ResetContrasenaViewModel model)
        {
            if (!ModelState.IsValid) return View(model);

            var t = await _db.TokensRecuperacion
                .Include(x => x.Usuario)
                .FirstOrDefaultAsync(x =>
                    x.Token == model.Token &&
                    !x.Usado &&
                    x.FechaExpiracion > DateTime.Now);

            if (t == null)
            {
                ModelState.AddModelError("", "El enlace no es válido o ha expirado.");
                return View(model);
            }

            var hash = new List<byte[]>();
            t.Usuario.Contrasena = _passwordEncripter.Encript(model.NuevaContrasena, out hash);
            t.Usuario.HashKey = hash[0];
            t.Usuario.HashIV = hash[1];
            t.Usuario.FechaModificacion = DateTime.Now;
            t.Usado = true;

            await _db.SaveChangesAsync();

            TempData["ContrasenaReset"] = true;
            return RedirectToAction("Login");
        }

        // ── Registro y edición ────────────────────────────────────────────────

        [AuthorizeRole("Administrador")]
        public ActionResult Register()
        {
            ViewBag.Rol = _db.Rol
                .Select(r => new SelectListItem { Value = r.IdRol.ToString(), Text = r.DescripcionRol })
                .ToList();
            ViewBag.Torres = _db.Torres.OrderBy(t => t.NombreTorre)
                .Select(t => new SelectListItem { Value = t.IdTorre.ToString(), Text = t.NombreTorre })
                .ToList();
            return View();
        }

        // AJAX: aptos disponibles (sin propietario) por torre
        public JsonResult AptosDisponiblesPorTorre(int idTorre)
        {
            var ocupados = _db.Propietarios.Select(p => p.IdApto).ToList();
            var aptos = _db.Aptos
                .Where(a => a.IdTorre == idTorre && !ocupados.Contains(a.IdApto))
                .OrderBy(a => a.NombreApto)
                .Select(a => new { idApto = a.IdApto, nombre = a.NombreApto })
                .ToList();
            return Json(aptos, JsonRequestBehavior.AllowGet);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Register(Usuario model, int? IdAptoResidente)
        {
            if (ModelState.IsValid)
            {
                var hash = new List<byte[]>();
                model.Contrasena = _passwordEncripter.Encript(model.Contrasena, out hash);
                model.HashKey = hash[0];
                model.HashIV = hash[1];
                model.UsuarioCreacion = SessionHelper.UserId.Value;

                _db.Usuarios.Add(model);
                await _db.SaveChangesAsync();

                // Si es residente y seleccionó apartamento, crear propietario automáticamente
                var rolResidente = _db.Rol.FirstOrDefault(r => r.DescripcionRol == "Residente");
                if (rolResidente != null && model.IdRol == rolResidente.IdRol && IdAptoResidente.HasValue)
                {
                    var propietario = new Propietario
                    {
                        Nombres = model.Nombres,
                        Apellidos = model.Apellidos,
                        Correo = model.Correo,
                        Telefono = model.Telefono,
                        Celular = model.Telefono,
                        IdApto = IdAptoResidente.Value,
                        NumeroDocumento = "Pendiente",
                        IdTipoDocumento = _db.TiposDocumento.Select(t => t.IdTipoDocumento).FirstOrDefault(),
                        FechaCreacion = DateTime.Now,
                        UsuarioCreacion = SessionHelper.UserId.Value
                    };
                    _db.Propietarios.Add(propietario);
                    await _db.SaveChangesAsync();
                }

                TempData["SuccessMessage"] = "Usuario creado correctamente";
                return RedirectToAction("Index");
            }

            ViewBag.Rol = _db.Rol
                .Select(r => new SelectListItem { Value = r.IdRol.ToString(), Text = r.DescripcionRol })
                .ToList();
            ViewBag.Torres = _db.Torres.OrderBy(t => t.NombreTorre)
                .Select(t => new SelectListItem { Value = t.IdTorre.ToString(), Text = t.NombreTorre })
                .ToList();
            return View(model);
        }

        public async Task<ActionResult> Edit(int? id)
        {
            if (SessionHelper.Rol != "Administrador" && id != SessionHelper.UserId.Value)
                return RedirectToAction("Unauthorized", "Error");

            if (id == null)
                return new HttpStatusCodeResult(HttpStatusCode.BadRequest);

            Usuario usuario = await _db.Usuarios.FindAsync(id);
            if (usuario == null) return HttpNotFound();

            ViewBag.Rol = await _db.Rol
                .Select(r => new SelectListItem { Value = r.IdRol.ToString(), Text = r.DescripcionRol })
                .ToListAsync();
            return View(usuario);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Edit(Usuario model)
        {
            if (ModelState.IsValid)
            {
                if (!string.IsNullOrEmpty(model.NuevaContrasena))
                {
                    if (model.HashKey == null && model.HashIV == null)
                    {
                        var hash = new List<byte[]>();
                        model.Contrasena = _passwordEncripter.Encript(model.NuevaContrasena, out hash);
                        model.HashKey = hash[0];
                        model.HashIV = hash[1];
                    }
                    else
                    {
                        model.Contrasena = _passwordEncripter.Encript(
                            model.NuevaContrasena,
                            new List<byte[]>().AddHash(model.HashKey).AddHash(model.HashIV));
                    }
                }

                model.FechaModificacion = DateTime.Now;
                model.UsuarioModificacion = SessionHelper.UserId;

                _db.Entry(model).State = EntityState.Modified;
                await _db.SaveChangesAsync();

                TempData["SuccessMessage"] = "Usuario actualizado correctamente";
                return RedirectToAction("Index");
            }

            ViewBag.Rol = _db.Rol
                .Select(r => new SelectListItem { Value = r.IdRol.ToString(), Text = r.DescripcionRol })
                .ToList();
            return View(model);
        }

        // ── Eliminar usuario ──────────────────────────────────────────────────

        [AuthorizeRole("Administrador")]
        public ActionResult Delete(int? id)
        {
            if (id == null) return new HttpStatusCodeResult(HttpStatusCode.BadRequest);
            Usuario usuario = _db.Usuarios.Find(id);
            if (usuario == null) return HttpNotFound();
            return View(usuario);
        }

        [HttpPost]
        [AuthorizeRole("Administrador")]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Delete(int id)
        {
            var usuario = await _db.Usuarios.FindAsync(id);
            if (usuario == null) return HttpNotFound();

            int msgEnv = await _db.Mensajes.CountAsync(m => m.IdEmisor == id);
            int msgRec = await _db.Mensajes.CountAsync(m => m.IdReceptor == id);
            int reservas = await _db.Reservas.CountAsync(r => r.IdUsuario == id);
            int asist = await _db.AsistenciaEventos.CountAsync(a => a.IdUsuario == id);

            if (msgEnv > 0 || msgRec > 0 || reservas > 0 || asist > 0)
                return RedirectToAction("DeleteError", new { id });

            _db.Usuarios.Remove(usuario);
            await _db.SaveChangesAsync();
            TempData["SuccessMessage"] = "Usuario eliminado correctamente";
            return RedirectToAction("Index");
        }

        [AuthorizeRole("Administrador")]
        public async Task<ActionResult> DeleteError(int? id)
        {
            if (id == null) return RedirectToAction("Index");

            var usuario = await _db.Usuarios.FindAsync(id.Value);
            if (usuario == null) return RedirectToAction("Index");

            var vm = new DeleteUserBlockedViewModel
            {
                NombreCompleto = (usuario.Nombres + " " + usuario.Apellidos).Trim(),
                Correo = usuario.Correo,
                MensajesEnviados = await _db.Mensajes.CountAsync(m => m.IdEmisor == id),
                MensajesRecibidos = await _db.Mensajes.CountAsync(m => m.IdReceptor == id),
                Reservas = await _db.Reservas.CountAsync(r => r.IdUsuario == id),
                AsistenciaEventos = await _db.AsistenciaEventos.CountAsync(a => a.IdUsuario == id)
            };

            return View(vm);
        }

        // ── Envío de correo SMTP (Gmail) ──────────────────────────────────────
        private static bool EnviarCorreoRecuperacion(
            string destino, string nombre, string enlace, out string error)
        {
            error = null;
            try
            {
                string usuario = ConfigurationManager.AppSettings["SmtpUsuario"];
                string clave = ConfigurationManager.AppSettings["SmtpClave"];

                if (string.IsNullOrWhiteSpace(clave) || clave == "AQUI_VA_TU_CONTRASENA_DE_APP")
                {
                    error = "SmtpClave no configurada en Web.config.";
                    return false;
                }

                System.Net.ServicePointManager.SecurityProtocol =
                    System.Net.SecurityProtocolType.Tls12;

                string cuerpo = string.Format(@"
<html><head><meta charset='utf-8'/></head>
<body style='font-family:Segoe UI,sans-serif;background:#f1f5f9;padding:40px 20px;'>
<table width='540' cellpadding='0' cellspacing='0' align='center'
       style='background:#fff;border-radius:14px;overflow:hidden;
              box-shadow:0 4px 20px rgba(0,0,0,.08);'>
  <tr><td style='background:#1e3a8a;padding:28px 36px;text-align:center;'>
    <span style='font-size:22px;font-weight:800;color:#f8fafc;'>ResiApp</span>
  </td></tr>
  <tr><td style='padding:32px 36px;'>
    <p style='font-size:20px;font-weight:700;color:#1e293b;margin:0 0 16px;'>
      Recuperar contrase&#241;a
    </p>
    <p style='font-size:14px;color:#64748b;margin:0 0 20px;line-height:1.6;'>
      Hola <strong style='color:#1e293b;'>{0}</strong>, recibimos una solicitud para
      restablecer la contrase&#241;a de tu cuenta. El enlace expira en <strong>30 minutos</strong>.
    </p>
    <table cellpadding='0' cellspacing='0' align='center' style='margin:0 auto 24px;'>
      <tr><td style='background:#2563eb;border-radius:8px;'>
        <a href='{1}' style='display:block;padding:13px 32px;color:#fff;
                             font-size:15px;font-weight:700;text-decoration:none;'>
          Restablecer contrase&#241;a
        </a>
      </td></tr>
    </table>
    <p style='font-size:12px;color:#94a3b8;word-break:break-all;'>{1}</p>
    <p style='font-size:12px;color:#94a3b8;border-top:1px solid #f1f5f9;padding-top:16px;'>
      Si no solicitaste este cambio, ignora este correo.
    </p>
  </td></tr>
  <tr><td style='background:#f8fafc;padding:14px;text-align:center;border-top:1px solid #e2e8f0;'>
    <span style='font-size:11px;color:#94a3b8;'>
      &copy; {2} ResiApp &mdash; Portal de Propiedad Horizontal
    </span>
  </td></tr>
</table>
</body></html>", nombre, enlace, DateTime.Now.Year);

                using (var msg = new MailMessage())
                {
                    msg.From = new MailAddress(usuario, "ResiApp", Encoding.UTF8);
                    msg.To.Add(destino);
                    msg.Subject = "Recupera tu acceso - ResiApp";
                    msg.Body = cuerpo;
                    msg.IsBodyHtml = true;
                    msg.SubjectEncoding = Encoding.UTF8;
                    msg.BodyEncoding = Encoding.UTF8;

                    using (var smtp = new SmtpClient("smtp.gmail.com", 587))
                    {
                        smtp.EnableSsl = true;
                        smtp.DeliveryMethod = SmtpDeliveryMethod.Network;
                        smtp.UseDefaultCredentials = false;
                        smtp.Credentials = new NetworkCredential(usuario, clave);
                        smtp.Timeout = 20000;
                        smtp.Send(msg);
                    }
                }
                return true;
            }
            catch (SmtpException ex)
            {
                error = string.Format("SMTP ({0}): {1}", (int)ex.StatusCode,
                    ex.InnerException != null ? ex.InnerException.Message : ex.Message);
                return false;
            }
            catch (Exception ex)
            {
                error = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                return false;
            }
        }

        // ── Plantilla Excel usuarios ──────────────────────────────────────

        [AuthorizeRole("Administrador")]
        public ActionResult DescargarPlantillaUsuarios()
        {
            using (var wb = new XLWorkbook())
            {
                var ws = wb.Worksheets.Add("Usuarios");
                var bgAzul = XLColor.FromHtml("#2563eb");
                var bdColor = XLColor.FromHtml("#e2e8f0");

                string[] hdrs = { "NOMBRES", "APELLIDOS", "CORREO", "TELEFONO", "ROL", "CONTRASENA", "TORRE", "APARTAMENTO" };

                for (int c = 1; c <= hdrs.Length; c++)
                {
                    var cell = ws.Cell(1, c);
                    cell.Value = hdrs[c - 1];
                    cell.Style.Font.Bold = true;
                    cell.Style.Font.FontSize = 11;
                    cell.Style.Font.FontColor = XLColor.White;
                    cell.Style.Fill.BackgroundColor = bgAzul;
                    cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                    cell.Style.Border.OutsideBorderColor = XLColor.FromHtml("#1d4ed8");
                }
                ws.Row(1).Height = 24;

                // Nota de ayuda en fila 2
                var nota = ws.Cell(2, 1);
                nota.Value = "* ROL: Administrador o Residente | TORRE y APARTAMENTO: solo para Residentes";
                nota.Style.Font.Italic = true;
                nota.Style.Font.FontColor = XLColor.FromHtml("#64748b");
                ws.Range(2, 1, 2, hdrs.Length).Merge();

                // Filas de ejemplo
                object[][] ejemplos = {
                    new object[] { "Juan", "Rodriguez", "juan@email.com", "3001234567", "Residente", "Resi2025*", "Torre 1", "101" },
                    new object[] { "Maria", "Gomez", "maria@email.com", "3109876543", "Residente", "Resi2025*", "Torre 1", "102" },
                    new object[] { "Carlos", "Admin", "admin@email.com", "3201234567", "Administrador", "Admin2025*", "", "" },
                };

                for (int r = 0; r < ejemplos.Length; r++)
                {
                    var bg = (r % 2 == 0) ? XLColor.FromHtml("#f0f7ff") : XLColor.White;
                    for (int c = 0; c < ejemplos[r].Length; c++)
                    {
                        var cell = ws.Cell(r + 3, c + 1);
                        cell.Value = ejemplos[r][c]?.ToString() ?? "";
                        cell.Style.Fill.BackgroundColor = bg;
                        cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                        cell.Style.Border.OutsideBorderColor = bdColor;
                    }
                    ws.Row(r + 3).Height = 18;
                }

                ws.Columns().AdjustToContents();
                for (int c = 1; c <= hdrs.Length; c++)
                    if (ws.Column(c).Width < 16) ws.Column(c).Width = 16;

                using (var ms = new MemoryStream())
                {
                    wb.SaveAs(ms);
                    return File(ms.ToArray(),
                        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                        "PlantillaUsuarios.xlsx");
                }
            }
        }

        // ── Importar usuarios desde Excel ─────────────────────────────────

        [AuthorizeRole("Administrador")]
        public ActionResult ImportarUsuarios() => View();

        [HttpPost]
        [AuthorizeRole("Administrador")]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> ImportarUsuarios(HttpPostedFileBase archivoExcel)
        {
            var resultado = new ImportarUsuariosViewModel();

            if (archivoExcel == null || archivoExcel.ContentLength == 0)
            { resultado.Error = "Selecciona un archivo .xlsx válido."; return View(resultado); }

            if (!Path.GetExtension(archivoExcel.FileName).Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
            { resultado.Error = "Solo se aceptan archivos .xlsx."; return View(resultado); }

            try
            {
                var roles = _db.Rol.ToList();
                var torres = _db.Torres.ToList();
                var aptos = _db.Aptos.ToList();
                var tipoDoc = _db.TiposDocumento.FirstOrDefault();

                using (var ms = new MemoryStream())
                {
                    archivoExcel.InputStream.CopyTo(ms);
                    ms.Position = 0;
                    using (var wb = new XLWorkbook(ms))
                    {
                        var ws = wb.Worksheet(1);
                        int fila = 3; // empieza en fila 3 (1=encabezados, 2=nota)

                        while (!ws.Row(fila).IsEmpty())
                        {
                            string nombres = ws.Cell(fila, 1).GetString().Trim();
                            string apellidos = ws.Cell(fila, 2).GetString().Trim();
                            string correo = ws.Cell(fila, 3).GetString().Trim();
                            string telefono = ws.Cell(fila, 4).GetString().Trim();
                            string rolNombre = ws.Cell(fila, 5).GetString().Trim();
                            string contrasena = ws.Cell(fila, 6).GetString().Trim();
                            string torreNombre = ws.Cell(fila, 7).GetString().Trim();
                            string aptoNombre = ws.Cell(fila, 8).GetString().Trim();

                            if (string.IsNullOrEmpty(nombres) || string.IsNullOrEmpty(correo))
                            { resultado.Errores.Add($"Fila {fila}: Nombres y Correo son obligatorios."); fila++; continue; }

                            if (_db.Usuarios.Any(u => u.Correo == correo))
                            { resultado.Errores.Add($"Fila {fila}: El correo '{correo}' ya está registrado."); fila++; continue; }

                            var rol = roles.FirstOrDefault(r => r.DescripcionRol.Equals(rolNombre, StringComparison.OrdinalIgnoreCase));
                            if (rol == null)
                            { resultado.Errores.Add($"Fila {fila}: Rol '{rolNombre}' no existe. Use 'Administrador' o 'Residente'."); fila++; continue; }

                            var hash = new List<byte[]>();
                            string pass = string.IsNullOrEmpty(contrasena) ? "Resi2025*" : contrasena;
                            string passEncriptada = _passwordEncripter.Encript(pass, out hash);

                            var usuario = new Usuario
                            {
                                Nombres = nombres,
                                Apellidos = apellidos,
                                Correo = correo,
                                Telefono = telefono,
                                IdRol = rol.IdRol,
                                Contrasena = passEncriptada,
                                HashKey = hash[0],
                                HashIV = hash[1],
                                UsuarioCreacion = SessionHelper.UserId.Value,
                                FechaCreacion = DateTime.Now
                            };
                            _db.Usuarios.Add(usuario);
                            await _db.SaveChangesAsync();

                            // Si es residente, crear propietario
                            if (rol.DescripcionRol == "Residente" && !string.IsNullOrEmpty(torreNombre) && !string.IsNullOrEmpty(aptoNombre))
                            {
                                var torre = torres.FirstOrDefault(t => t.NombreTorre.Equals(torreNombre, StringComparison.OrdinalIgnoreCase));
                                var apto = torre != null ? aptos.FirstOrDefault(a => a.IdTorre == torre.IdTorre && a.NombreApto.Equals(aptoNombre, StringComparison.OrdinalIgnoreCase)) : null;

                                if (apto != null)
                                {
                                    _db.Propietarios.Add(new Propietario
                                    {
                                        Nombres = nombres,
                                        Apellidos = apellidos,
                                        Correo = correo,
                                        Telefono = telefono,
                                        Celular = telefono,
                                        IdApto = apto.IdApto,
                                        NumeroDocumento = "Pendiente",
                                        IdTipoDocumento = tipoDoc?.IdTipoDocumento ?? 1,
                                        FechaCreacion = DateTime.Now,
                                        UsuarioCreacion = SessionHelper.UserId.Value
                                    });
                                    await _db.SaveChangesAsync();
                                }
                                else
                                    resultado.Advertencias.Add($"Fila {fila}: Usuario '{correo}' creado pero no se encontró Torre '{torreNombre}' / Apto '{aptoNombre}'.");
                            }

                            resultado.Creados++;
                            fila++;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                resultado.Error = "Error al procesar el archivo: " + ex.Message;
            }

            return View(resultado);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _db.Dispose();
            base.Dispose(disposing);
        }
    }
}
