using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ResiApp.Models
{
    public class ZonaComun
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int IdZonaComun { get; set; }

        [Display(Name = "Nombre")]
        [Required(ErrorMessage = "El nombre es obligatorio")]
        [StringLength(100)]
        public string Nombre { get; set; }

        [Display(Name = "Descripción")]
        [StringLength(500)]
        public string Descripcion { get; set; }

        [Display(Name = "Capacidad máxima")]
        [Required(ErrorMessage = "La capacidad es obligatoria")]
        [Range(1, 9999, ErrorMessage = "La capacidad debe ser mayor a 0")]
        public int Capacidad { get; set; }

        [Display(Name = "Disponible")]
        public bool Activo { get; set; } = true;

        [ScaffoldColumn(false)]
        public DateTime FechaCreacion { get; set; } = DateTime.Now;

        [ScaffoldColumn(false)]
        public int UsuarioCreacion { get; set; }

        [ScaffoldColumn(false)]
        public DateTime? FechaModificacion { get; set; }

        [ScaffoldColumn(false)]
        public int? UsuarioModificacion { get; set; }

        public virtual ICollection<Reserva> Reservas { get; set; }
    }
}
