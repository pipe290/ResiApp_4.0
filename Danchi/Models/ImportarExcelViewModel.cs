using System.Collections.Generic;

namespace ResiApp.Models
{
    public class ImportarExcelViewModel
    {
        public int FilasImportadas   { get; set; }
        public int FilasOmitidas     { get; set; }
        public int TorresCreadas     { get; set; }
        public int AptosCreados      { get; set; }
        public int UsuariosCreados   { get; set; }
        public string Error          { get; set; }
        public List<string> Errores  { get; set; } = new List<string>();
        public bool Procesado        { get; set; }
    }
}
