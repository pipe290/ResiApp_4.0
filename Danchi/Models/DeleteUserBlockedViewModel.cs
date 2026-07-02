namespace ResiApp.Models
{
    public class DeleteUserBlockedViewModel
    {
        public string NombreCompleto    { get; set; }
        public string Correo            { get; set; }
        public int    MensajesEnviados  { get; set; }
        public int    MensajesRecibidos { get; set; }
        public int    Reservas          { get; set; }
        public int    AsistenciaEventos { get; set; }

        public int TotalBloqueos =>
            MensajesEnviados + MensajesRecibidos + Reservas + AsistenciaEventos;
    }
}
