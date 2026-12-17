using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SGCP.Api.Dominio.Entidades;

namespace SGCP.Api.Datos.Configuraciones;

public class ConfiguracionFidelidadConfiguration : IEntityTypeConfiguration<ConfiguracionFidelidad>
{
    public void Configure(EntityTypeBuilder<ConfiguracionFidelidad> b)
    {
        b.ToTable("ConfiguracionesFidelidad");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Porcentaje).HasPrecision(5, 2);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.ActualizadaPorId).OnDelete(DeleteBehavior.Restrict);
        b.HasData(new ConfiguracionFidelidad { Id = ConfiguracionFidelidad.Unica, Activa = true, MesesAntiguedad = 6, PedidosMinimos = 5, Porcentaje = 5 });
    }
}
