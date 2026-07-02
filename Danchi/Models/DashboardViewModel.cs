using System.Collections.Generic;

namespace ResiApp.Models
{
    public class DashboardViewModel
    {
        public int TotalTorres        { get; set; }
        public int TotalAptos         { get; set; }
        public int TotalPropietarios  { get; set; }
        public int TotalUsuarios      { get; set; }
        public int ReservasPendientes { get; set; }

        public Dictionary<string, int> MensajesEnviadosPorMes  { get; set; }
        public Dictionary<string, int> MensajesRecibidosPorMes { get; set; }
        public Dictionary<string, int> ReservasPorMes          { get; set; }
        public Dictionary<string, int> EventosPorMes           { get; set; }
        public Dictionary<string, int> PropietariosPorTorre    { get; set; }
    }
}
