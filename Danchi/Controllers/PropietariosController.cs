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
using ResiApp.Security;
using ClosedXML.Excel;
using iTextSharp.text;
using iTextSharp.text.pdf;
using System.IO;

namespace ResiApp.Controllers
{
    [Authorize]
    public class PropietariosController : Controller
    {
        private readonly ResiAppDBContext _db;
        private readonly IPasswordEncripter _passwordEncripter;

        public PropietariosController(ResiAppDBContext db, IPasswordEncripter passwordEncripter)
        {
            _db = db;
            _passwordEncripter = passwordEncripter;
        }

        [AuthorizeRole("Administrador")]
        public async Task<ActionResult> Index()
        {
            var propietarios = _db.Propietarios.Include(p => p.Apto).Include(p => p.TiposDocumento);
            return View(await propietarios.ToListAsync());
        }

        [AuthorizeRole("Administrador")]
        public ActionResult Create()
        {
            ViewBag.IdTipoDocumento = new SelectList(_db.TiposDocumento.ToList(), "IdTipoDocumento", "Abreviatura");
            ViewBag.Torres = new SelectList(_db.Torres.OrderBy(t => t.NombreTorre).ToList(), "IdTorre", "NombreTorre");
            return View(new Propietario());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        // AJAX: apartamentos disponibles (sin propietario) por torre
        public JsonResult AptosPorTorre(int idTorre)
        {
            var aptosOcupados = _db.Propietarios.Select(p => p.IdApto).ToList();
            var aptos = _db.Aptos
                .Where(a => a.IdTorre == idTorre && !aptosOcupados.Contains(a.IdApto))
                .OrderBy(a => a.NombreApto)
                .Select(a => new { idApto = a.IdApto, nombre = a.NombreApto })
                .ToList();
            return Json(aptos, JsonRequestBehavior.AllowGet);
        }

        // AJAX: lista de usuarios residentes para el selector
        public JsonResult UsuariosResidentes()
        {
            var usuarios = _db.Usuarios
                .Where(u => u.Rol.DescripcionRol == "Residente")
                .OrderBy(u => u.Nombres)
                .Select(u => new { correo = u.Correo, nombres = u.Nombres, apellidos = u.Apellidos })
                .ToList();
            return Json(usuarios, JsonRequestBehavior.AllowGet);
        }

        // AJAX: datos de un usuario por correo para autocompletar propietario
        public JsonResult DatosUsuarioPorCorreo(string correo)
        {
            var u = _db.Usuarios.FirstOrDefault(x => x.Correo == correo);
            if (u == null) return Json(null, JsonRequestBehavior.AllowGet);
            return Json(new
            {
                nombres = u.Nombres,
                apellidos = u.Apellidos,
                correo = u.Correo
            }, JsonRequestBehavior.AllowGet);
        }

        public async Task<ActionResult> Create(Propietario propietario)
        {
            if (ModelState.IsValid)
            {
                propietario.UsuarioCreacion = SessionHelper.UserId.Value;
                _db.Propietarios.Add(propietario);
                await _db.SaveChangesAsync();
                TempData["SuccessMessage"] = "Propietario guardado exitosamente";
                return RedirectToAction("Index");
            }
            ViewBag.IdApto = new SelectList(_db.Aptos, "IdApto", "NombreApto", propietario.IdApto);
            ViewBag.IdTipoDocumento = new SelectList(_db.TiposDocumento, "IdTipoDocumento", "Abreviatura", propietario.IdTipoDocumento);
            return View(propietario);
        }

        [AuthorizeRole("Administrador")]
        public async Task<ActionResult> Edit(int? id)
        {
            if (id == null) return new HttpStatusCodeResult(HttpStatusCode.BadRequest);
            Propietario propietario = await _db.Propietarios.FindAsync(id);
            if (propietario == null) return HttpNotFound();
            ViewBag.IdApto = new SelectList(_db.Aptos, "IdApto", "NombreApto", propietario.IdApto);
            ViewBag.IdTipoDocumento = new SelectList(_db.TiposDocumento, "IdTipoDocumento", "Abreviatura", propietario.IdTipoDocumento);
            return View(propietario);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Edit(Propietario propietario)
        {
            if (ModelState.IsValid)
            {
                propietario.UsuarioModificacion = SessionHelper.UserId.Value;
                propietario.FechaModificacion = DateTime.Now;
                _db.Entry(propietario).State = EntityState.Modified;
                await _db.SaveChangesAsync();
                TempData["SuccessMessage"] = "Propietario actualizado exitosamente";
                return RedirectToAction("Index");
            }
            ViewBag.IdApto = new SelectList(_db.Aptos, "IdApto", "NombreApto", propietario.IdApto);
            ViewBag.IdTipoDocumento = new SelectList(_db.TiposDocumento, "IdTipoDocumento", "Abreviatura", propietario.IdTipoDocumento);
            return View(propietario);
        }

        [AuthorizeRole("Administrador")]
        public async Task<ActionResult> Delete(int? id)
        {
            if (id == null) return new HttpStatusCodeResult(HttpStatusCode.BadRequest);
            Propietario propietario = await _db.Propietarios.FindAsync(id);
            if (propietario == null) return HttpNotFound();
            return View(propietario);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> Delete(int id)
        {
            Propietario propietario = await _db.Propietarios.FindAsync(id);
            _db.Propietarios.Remove(propietario);
            await _db.SaveChangesAsync();
            TempData["SuccessMessage"] = "Propietario eliminado exitosamente";
            return RedirectToAction("Index");
        }

        // ===== EXPORTAR PDF =====
        [AuthorizeRole("Administrador")]
        public ActionResult ExportarEventosPDF()
        {
            try
            {
                var lista = _db.Propietarios
                    .Include(x => x.TiposDocumento)
                    .Include(x => x.Apto)
                    .Include("Apto.Torre")
                    .ToList()
                    .OrderBy(x => x.Apto != null ? x.Apto.IdTorre : int.MaxValue)
                    .ThenBy(x => x.Apto != null ? x.Apto.NombreApto : "")
                    .ThenBy(x => x.Apellidos ?? "")
                    .ToList();

                var paginaRect = new iTextSharp.text.Rectangle(792f, 612f);
                var ms = new MemoryStream();
                var doc = new iTextSharp.text.Document(paginaRect, 20f, 20f, 30f, 30f);
                var wrt = PdfWriter.GetInstance(doc, ms);
                wrt.CloseStream = false;
                doc.Open();

                var bfBold = BaseFont.CreateFont(BaseFont.HELVETICA_BOLD, BaseFont.WINANSI, BaseFont.NOT_EMBEDDED);
                var bfNormal = BaseFont.CreateFont(BaseFont.HELVETICA, BaseFont.WINANSI, BaseFont.NOT_EMBEDDED);
                var fTitle = new Font(bfBold, 14, Font.NORMAL);
                var fHeader = new Font(bfBold, 9, Font.NORMAL, BaseColor.WHITE);
                var fCell = new Font(bfNormal, 8, Font.NORMAL);
                var fSub = new Font(bfNormal, 8, Font.ITALIC);

                var paraTitulo = new Paragraph("Lista de Propietarios", fTitle);
                paraTitulo.Alignment = Element.ALIGN_CENTER;
                doc.Add(paraTitulo);

                var paraFecha = new Paragraph("Generado: " + DateTime.Now.ToString("dd/MM/yyyy HH:mm"), fSub);
                paraFecha.Alignment = Element.ALIGN_CENTER;
                doc.Add(paraFecha);
                doc.Add(Chunk.NEWLINE);

                var tabla = new PdfPTable(7);
                tabla.WidthPercentage = 100;
                tabla.SetWidths(new float[] { 14, 14, 9, 15, 18, 18, 12 });

                var bgHdr = new BaseColor(37, 99, 235);
                foreach (var titulo in new[] { "Torre", "Apto", "Tipo Doc", "No. Documento", "Apellidos", "Nombres", "Telefono" })
                {
                    var c = new PdfPCell(new Phrase(titulo, fHeader));
                    c.BackgroundColor = bgHdr;
                    c.HorizontalAlignment = Element.ALIGN_CENTER;
                    c.Padding = 5f;
                    tabla.AddCell(c);
                }

                var bgAlt = new BaseColor(239, 246, 255);
                int fila = 0;

                if (lista.Count == 0)
                {
                    var cVacio = new PdfPCell(new Phrase("No hay propietarios registrados.", fSub));
                    cVacio.Colspan = 7;
                    cVacio.HorizontalAlignment = Element.ALIGN_CENTER;
                    cVacio.Padding = 10f;
                    tabla.AddCell(cVacio);
                }
                else
                {
                    foreach (var p in lista)
                    {
                        var bg = (fila++ % 2 == 0) ? BaseColor.WHITE : bgAlt;
                        AgregarCelda(tabla, p.Apto?.Torre?.NombreTorre ?? "", fCell, bg);
                        AgregarCelda(tabla, p.Apto?.NombreApto ?? "", fCell, bg);
                        AgregarCelda(tabla, p.TiposDocumento?.Abreviatura ?? "", fCell, bg);
                        AgregarCelda(tabla, p.NumeroDocumento ?? "", fCell, bg);
                        AgregarCelda(tabla, p.Apellidos ?? "", fCell, bg);
                        AgregarCelda(tabla, p.Nombres ?? "", fCell, bg);
                        AgregarCelda(tabla, !string.IsNullOrWhiteSpace(p.Telefono) ? p.Telefono : (p.Celular ?? ""), fCell, bg);
                    }
                }

                doc.Add(tabla);
                doc.Close();

                return File(ms.ToArray(), "application/pdf", "Propietarios.pdf");
            }
            catch (Exception ex)
            {
                var inner = ex.InnerException?.Message ?? "";
                TempData["ErrorMessage"] = "Error al generar PDF: " + ex.Message
                    + (string.IsNullOrEmpty(inner) ? "" : " | " + inner);
                return RedirectToAction("Index");
            }
        }

        private static void AgregarCelda(PdfPTable tabla, string texto, Font fuente, BaseColor fondo)
        {
            var c = new PdfPCell(new Phrase(texto ?? "", fuente));
            c.BackgroundColor = fondo;
            c.Padding = 4f;
            tabla.AddCell(c);
        }

        // ===== IMPORTAR EXCEL =====

        [AuthorizeRole("Administrador")]
        public ActionResult ImportarExcel() => View();

        [HttpPost]
        [AuthorizeRole("Administrador")]
        [ValidateAntiForgeryToken]
        public async Task<ActionResult> ImportarExcel(HttpPostedFileBase archivoExcel)
        {
            var res = new ImportarExcelViewModel();

            if (archivoExcel == null || archivoExcel.ContentLength == 0)
            {
                res.Error = "Selecciona un archivo .xlsx válido.";
                return View(res);
            }
            if (!Path.GetExtension(archivoExcel.FileName).Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
            {
                res.Error = "Solo se aceptan archivos .xlsx (Excel 2007 o superior).";
                return View(res);
            }

            try
            {
                var filas = LeerXlsxConClosedXML(archivoExcel.InputStream);
                var tiposDoc = await _db.TiposDocumento.ToListAsync();
                var rolRes = await _db.Rol.FirstOrDefaultAsync(r => r.DescripcionRol == "Residente");
                int rowNum = 1;

                // Desactivar validación de EF para import masivo (manejamos errores manualmente)
                _db.Configuration.ValidateOnSaveEnabled = false;

                foreach (var cols in filas)
                {
                    rowNum++;

                    // A=Torre  B=Apto  C=TipoDoc  D=NumDoc  E=Apellidos  F=Nombres
                    // G=Correo H=Tel   I=Cel       J=ContrasenaInicial
                    string nombreTorre = Cel(cols, 0);
                    string nombreApto = Cel(cols, 1);
                    string abrevDoc = Cel(cols, 2);
                    string numDoc = Cel(cols, 3);
                    string apellidos = Cel(cols, 4);
                    string nombres = Cel(cols, 5);
                    string correo = Cel(cols, 6);
                    string telefono = Cel(cols, 7);
                    string celular = Cel(cols, 8);
                    string password = Cel(cols, 9);

                    if (string.IsNullOrWhiteSpace(nombreTorre) || string.IsNullOrWhiteSpace(numDoc) ||
                        string.IsNullOrWhiteSpace(apellidos) || string.IsNullOrWhiteSpace(nombres))
                    {
                        res.FilasOmitidas++;
                        res.Errores.Add($"Fila {rowNum}: Torre, Documento, Apellidos o Nombres estan vacios.");
                        continue;
                    }

                    if (numDoc.Length > 11)
                    {
                        res.FilasOmitidas++;
                        res.Errores.Add($"Fila {rowNum}: NumeroDocumento '{numDoc}' excede 11 caracteres.");
                        continue;
                    }
                    if (apellidos.Length > 50)
                    {
                        res.FilasOmitidas++;
                        res.Errores.Add($"Fila {rowNum}: Apellidos excede 50 caracteres.");
                        continue;
                    }
                    if (nombres.Length > 50)
                    {
                        res.FilasOmitidas++;
                        res.Errores.Add($"Fila {rowNum}: Nombres excede 50 caracteres.");
                        continue;
                    }

                    // Correo es requerido en el modelo; si viene vacío usamos un placeholder
                    if (string.IsNullOrWhiteSpace(correo))
                        correo = $"prop.{numDoc}@sin-correo.com";

                    // 1. Torre — crear si no existe
                    var torre = await _db.Torres.FirstOrDefaultAsync(t => t.NombreTorre == nombreTorre);
                    if (torre == null)
                    {
                        torre = new Torre
                        {
                            NombreTorre = nombreTorre,
                            UsuarioCreacion = SessionHelper.UserId.Value,
                            FechaCreacion = DateTime.Now
                        };
                        _db.Torres.Add(torre);
                        await _db.SaveChangesAsync();
                        res.TorresCreadas++;
                    }

                    // 2. Apto — crear si no existe en esa torre
                    var apto = await _db.Aptos.FirstOrDefaultAsync(
                        a => a.NombreApto == nombreApto && a.IdTorre == torre.IdTorre);

                    if (apto == null && !string.IsNullOrWhiteSpace(nombreApto))
                    {
                        apto = new Apto
                        {
                            NombreApto = nombreApto,
                            IdTorre = torre.IdTorre,
                            UsuarioCreacion = SessionHelper.UserId.Value,
                            FechaCreacion = DateTime.Now
                        };
                        _db.Aptos.Add(apto);
                        await _db.SaveChangesAsync();
                        res.AptosCreados++;
                    }

                    if (apto == null)
                    {
                        res.FilasOmitidas++;
                        res.Errores.Add($"Fila {rowNum}: no se pudo determinar el Apto (columna B vacía).");
                        continue;
                    }

                    // 3. Tipo de documento
                    var tipoDoc = tiposDoc.FirstOrDefault(
                        t => t.Abreviatura.Equals(abrevDoc, StringComparison.OrdinalIgnoreCase));
                    if (tipoDoc == null)
                    {
                        res.FilasOmitidas++;
                        res.Errores.Add($"Fila {rowNum}: tipo documento '{abrevDoc}' no encontrado (use CC, CE, TI, PA).");
                        continue;
                    }

                    // 4. Propietario — omitir si ya existe
                    bool existeProp = await _db.Propietarios.AnyAsync(p => p.NumeroDocumento == numDoc);
                    if (existeProp)
                    {
                        res.FilasOmitidas++;
                        res.Errores.Add($"Fila {rowNum}: documento '{numDoc}' ya registrado.");
                        continue;
                    }

                    _db.Propietarios.Add(new Propietario
                    {
                        IdTipoDocumento = tipoDoc.IdTipoDocumento,
                        NumeroDocumento = numDoc,
                        Apellidos = apellidos,
                        Nombres = nombres,
                        Correo = correo,
                        Telefono = string.IsNullOrWhiteSpace(telefono) ? null : telefono,
                        Celular = string.IsNullOrWhiteSpace(celular) ? null : celular,
                        IdApto = apto.IdApto,
                        UsuarioCreacion = SessionHelper.UserId.Value,
                        FechaCreacion = DateTime.Now
                    });
                    // Guardar inmediatamente para que este propietario no quede pendiente
                    // cuando en la siguiente iteracion se creen Torres o Aptos nuevos.
                    await _db.SaveChangesAsync();
                    res.FilasImportadas++;

                    // 5. Usuario — crear solo si hay correo REAL + contraseña
                    bool correoReal = !correo.EndsWith("@sin-correo.com");
                    if (correoReal && !string.IsNullOrWhiteSpace(password) && rolRes != null)
                    {
                        bool existeUser = await _db.Usuarios.AnyAsync(u => u.Correo == correo);
                        if (!existeUser)
                        {
                            var hashList = new List<byte[]>();
                            string encPass = _passwordEncripter.Encript(password, out hashList);
                            _db.Usuarios.Add(new Usuario
                            {
                                Correo = correo,
                                Contrasena = encPass,
                                HashKey = hashList[0],
                                HashIV = hashList[1],
                                Nombres = nombres,
                                Apellidos = apellidos,
                                Telefono = string.IsNullOrWhiteSpace(telefono) ? null : telefono,
                                IdRol = rolRes.IdRol,
                                UsuarioCreacion = SessionHelper.UserId.Value,
                                FechaCreacion = DateTime.Now
                            });
                            await _db.SaveChangesAsync();
                            res.UsuariosCreados++;
                        }
                    }
                }

                res.Procesado = true;
                if (res.FilasImportadas == 0 && res.FilasOmitidas == 0 && res.Error == null)
                    res.Error = "El archivo no contiene filas de datos o todas estaban vacias.";
            }
            catch (Exception ex)
            {
                res.Error = "Error al procesar el archivo: " + ex.Message;
            }
            finally
            {
                _db.Configuration.ValidateOnSaveEnabled = true;
            }

            return View(res);
        }

        // Lee .xlsx usando ClosedXML.
        // Copia a MemoryStream primero porque el InputStream del upload puede no ser seekable.
        private static List<string[]> LeerXlsxConClosedXML(Stream stream)
        {
            var rows = new List<string[]>();

            using (var ms = new MemoryStream())
            {
                stream.CopyTo(ms);
                ms.Position = 0;

                using (var wb = new XLWorkbook(ms))
                {
                    var ws = wb.Worksheet(1);
                    var lastRow = ws.LastRowUsed();
                    if (lastRow == null) return rows;

                    int totalRows = lastRow.RowNumber();
                    for (int r = 2; r <= totalRows; r++)
                    {
                        var vals = new string[10];
                        for (int c = 1; c <= 10; c++)
                            vals[c - 1] = LeerCelda(ws.Cell(r, c));

                        if (vals.All(string.IsNullOrWhiteSpace)) continue;
                        rows.Add(vals);
                    }
                }
            }
            return rows;
        }

        // Extrae texto de una celda de forma segura sin importar si el valor interno
        // es double, string, DateTime o bool. GetValue<string>() puede lanzar
        // FormatException/InvalidCastException cuando Excel guarda un numero como double.
        private static string LeerCelda(IXLCell celda)
        {
            if (celda.IsEmpty()) return "";
            try
            {
                var val = celda.Value;
                if (val is double d) return d.ToString("0");
                if (val is string s) return s.Trim();
                return val?.ToString()?.Trim() ?? "";
            }
            catch { return ""; }
        }

        private static string Cel(string[] arr, int i) =>
            (arr != null && i < arr.Length ? arr[i] : null)?.Trim() ?? "";

        // ===== DESCARGAR PLANTILLA =====

        [AuthorizeRole("Administrador")]
        public ActionResult DescargarPlantilla()
        {
            using (var wb = new XLWorkbook())
            {
                var ws = wb.Worksheets.Add("Propietarios");

                // ── Encabezados: MAYÚSCULAS, fondo azul, texto blanco, centrado ──
                var bgAzul = XLColor.FromHtml("#2563eb");
                string[] hdrs = {
                    "TORRE", "APTO", "TIPO DOCUMENTO", "NUMERO DOCUMENTO",
                    "APELLIDOS", "NOMBRES", "CORREO", "TELEFONO", "CELULAR", "CONTRASENA INICIAL"
                };

                for (int c = 1; c <= hdrs.Length; c++)
                {
                    var cell = ws.Cell(1, c);
                    cell.Value = hdrs[c - 1];
                    cell.Style.Font.Bold = true;
                    cell.Style.Font.FontSize = 11;
                    cell.Style.Font.FontColor = XLColor.White;
                    cell.Style.Fill.BackgroundColor = bgAzul;
                    cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                    cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                    cell.Style.Border.OutsideBorderColor = XLColor.FromHtml("#1d4ed8");
                }

                ws.Row(1).Height = 24;

                // ── Filas de ejemplo ──────────────────────────────────────────
                // Columnas numéricas (D, H, I) se fuerzan como texto para
                // evitar que Excel convierta a número o notación científica.
                object[][] ejemplos = {
                    new object[] { "Torre 1", "101", "CC",  "1234567890", "Rodriguez", "Juan",   "juan@email.com",   "3001234567", "3001234567", "Resi2025*" },
                    new object[] { "Torre 1", "102", "CC",  "9876543210", "Gomez",     "Maria",  "maria@email.com",  "3109876543", "",           ""          },
                    new object[] { "Torre 2", "201", "CE",  "5555555555", "Lopez",     "Carlos", "carlos@email.com", "",           "",           "Resi2025*" },
                };

                var bgFila1 = XLColor.FromHtml("#f0f7ff");
                var bgFila2 = XLColor.FromHtml("#ffffff");
                var bdColor = XLColor.FromHtml("#e2e8f0");

                for (int r = 0; r < ejemplos.Length; r++)
                {
                    var bgFila = (r % 2 == 0) ? bgFila1 : bgFila2;
                    for (int c = 0; c < ejemplos[r].Length; c++)
                    {
                        var cell = ws.Cell(r + 2, c + 1);
                        // Asignar string directamente: ClosedXML 0.95.x infiere DataType=Text
                        // automaticamente cuando el valor asignado es de tipo string.
                        // IXLCell.DataType no tiene setter publico en esta version.
                        cell.Value = ejemplos[r][c]?.ToString() ?? "";
                        cell.Style.Fill.BackgroundColor = bgFila;
                        cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
                        cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                        cell.Style.Border.OutsideBorderColor = bdColor;
                    }
                    ws.Row(r + 2).Height = 18;
                }

                // ── Auto-ajustar ancho de columnas ───────────────────────────
                ws.Columns().AdjustToContents();

                // Ancho mínimo para columnas de datos
                for (int c = 1; c <= hdrs.Length; c++)
                {
                    if (ws.Column(c).Width < 16) ws.Column(c).Width = 16;
                }

                using (var ms = new MemoryStream())
                {
                    wb.SaveAs(ms);
                    return File(ms.ToArray(),
                        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                        "Plantilla_Propietarios.xlsx");
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _db.Dispose();
            base.Dispose(disposing);
        }
    }
}
