using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SGCP.Api.Dominio.Entidades;

namespace SGCP.Api.Datos.Configuraciones;

public class CamaraConfiguration : IEntityTypeConfiguration<Camara>
{
    public void Configure(EntityTypeBuilder<Camara> b)
    {
        b.ToTable("Camaras");
        b.HasKey(x => x.Id);
        b.Property(x => x.Codigo).HasMaxLength(20);
        b.Property(x => x.Nombre).HasMaxLength(80);
        b.Property(x => x.Tipo).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.CapacidadKg).HasPrecision(12, 3);
        b.Property(x => x.TemperaturaMinima).HasPrecision(6, 2);
        b.Property(x => x.TemperaturaMaxima).HasPrecision(6, 2);
        b.HasIndex(x => x.Codigo).IsUnique();
    }
}
