using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ResiApp.Models
{
    public class Reserva
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int IdReserva { get; set; }

        [ScaffoldColumn(false)]
        public int IdUsuario { get; set; }

        [Display(Name = "Zona Común")]
        [Required(ErrorMessage = "Seleccione una zona común")]
        public int IdZonaComun { get; set; }

        [Display(Name = "Fecha de Reserva")]
        [Required]
        [DataType(DataType.Date)]
        public DateTime FechaReserva { get; set; }

        [Display(Name = "Hora de Inicio")]
        [Required]
        [DataType(DataType.Time)]
        public TimeSpan HoraInicio { get; set; }

        [Display(Name = "Hora de Finalización")]
        [Required]
        [DataType(DataType.Time)]
        public TimeSpan HoraFin { get; set; }

        [Display(Name = "Número de Invitados")]
        [Required]
        [Range(1, 999, ErrorMessage = "Ingrese un número de invitados válido")]
        public int NumInvitados { get; set; }

        [Display(Name = "Estado")]
        [StringLength(20)]
        public string Estado { get; set; } = "Activa";

        [ScaffoldColumn(false)]
        public DateTime FechaCreacion { get; set; } = DateTime.Now;

        [ScaffoldColumn(false)]
        public int UsuarioCreacion { get; set; }

        [ScaffoldColumn(false)]
        public DateTime? FechaModificacion { get; set; }

        [ScaffoldColumn(false)]
        public int? UsuarioModificacion { get; set; }

        public virtual Usuario Usuario { get; set; }
        public virtual ZonaComun ZonaComun { get; set; }
    }
}
