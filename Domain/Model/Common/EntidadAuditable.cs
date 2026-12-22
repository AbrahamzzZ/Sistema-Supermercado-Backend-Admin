
namespace Domain.Model.Common
{
    public abstract class EntidadAuditable
    {
        public int? Usuario_Creacion { get; set; }

        public DateTime Fecha_Creacion { get; set; }

        public int? Usuario_Modificacion { get; set; }

        public DateTime? Fecha_Modificacion { get; set; }
    }
}
