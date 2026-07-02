using System.Collections.Generic;

namespace ResiApp.Models
{
    public class UsuarioDashboardViewModel
    {
        public string NombreCompleto { get; set; }

        public List<Mensaje>    MensajesNoLeidos { get; set; }
        public List<Reserva>    MisReservas      { get; set; }
        public List<ZonaComun>  ZonasDisponibles { get; set; }

        public UsuarioDashboardViewModel()
        {
            MensajesNoLeidos = new List<Mensaje>();
            MisReservas      = new List<Reserva>();
            ZonasDisponibles = new List<ZonaComun>();
        }
    }
}
