using Domain.Model.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Domain.Context.Configuration
{
    public static class AuditoriaConfiguration
    {
        public static EntityTypeBuilder<T> ConfigurarAuditoria<T>(this EntityTypeBuilder<T> builder) where T : EntidadAuditable
        {
            builder.Property(e => e.Usuario_Creacion).HasColumnName("ID_USUARIO_CREACION");
            builder.Property(e => e.Fecha_Creacion)
                .HasColumnName("FECHA_CREACION")
                .HasColumnType("datetime2")
                .HasDefaultValueSql("(sysutcdatetime())")
                .ValueGeneratedOnAdd();
            builder.Property(e => e.Usuario_Modificacion).HasColumnName("ID_USUARIO_MODIFICACION");
            builder.Property(e => e.Fecha_Modificacion)
                .HasColumnName("FECHA_MODIFICACION")
                .HasColumnType("datetime2");
            return builder;
        }

        public static EntityTypeBuilder<T> ConfigurarEliminacionLogica<T>(this EntityTypeBuilder<T> builder) where T : class, IEliminable
        {
            builder.Property(e => e.Eliminado)
                .HasColumnName("ELIMINADO")
                .HasDefaultValue(false);
            return builder;
        }
    }
}
