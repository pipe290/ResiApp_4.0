using System.Collections.Generic;

namespace ResiApp.Models
{
    public class ImportarUsuariosViewModel
    {
        public int Creados { get; set; }
        public string Error { get; set; }
        public List<string> Errores { get; set; } = new List<string>();
        public List<string> Advertencias { get; set; } = new List<string>();
        public bool Procesado => Creados > 0 || Errores.Count > 0;
    }
}
