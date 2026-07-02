using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ResiApp.Models
{
    public class TokenRecuperacion
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int IdToken { get; set; }

        public int IdUsuario { get; set; }

        [Required]
        [StringLength(100)]
        public string Token { get; set; }

        public DateTime FechaExpiracion { get; set; }

        public bool Usado { get; set; }

        public virtual Usuario Usuario { get; set; }
    }
}
