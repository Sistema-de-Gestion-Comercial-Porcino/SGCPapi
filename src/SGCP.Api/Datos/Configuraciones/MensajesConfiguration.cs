using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SGCP.Api.Dominio.Entidades;
namespace SGCP.Api.Datos.Configuraciones;

public class PlantillaMensajeConfiguration : IEntityTypeConfiguration<PlantillaMensaje>
{
    public void Configure(EntityTypeBuilder<PlantillaMensaje> b)
    {
        b.ToTable("PlantillasMensaje");
        b.HasKey(x => x.Clave);
        b.Property(x => x.Clave).HasMaxLength(40);
        b.Property(x => x.Texto).HasMaxLength(1000).IsRequired();
    }
}

public class MensajeEnviadoConfiguration : IEntityTypeConfiguration<MensajeEnviado>
{
    public void Configure(EntityTypeBuilder<MensajeEnviado> b)
    {
        b.ToTable("MensajesEnviados");
        b.HasKey(x => x.Id);
        b.Property(x => x.Clave).HasMaxLength(40).IsRequired();
        b.Property(x => x.Referencia).HasMaxLength(80).IsRequired();
        b.Property(x => x.Canal).HasMaxLength(10).IsRequired();
        b.HasIndex(x => new { x.Clave, x.Referencia, x.EnviadoEn });
        b.HasIndex(x => x.EnviadoEn);
    }
}
