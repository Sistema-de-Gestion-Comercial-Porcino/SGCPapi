using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SGCP.Api.Dominio.Entidades;

namespace SGCP.Api.Datos.Configuraciones;

public class NotaVentaLineaConfiguration : IEntityTypeConfiguration<NotaVentaLinea>
{
    public void Configure(EntityTypeBuilder<NotaVentaLinea> b)
    {
        b.ToTable("NotasVentaLineas");
        b.HasKey(x => x.Id);
        b.Property(x => x.Cantidad).HasPrecision(12, 3);
        b.Property(x => x.Unidad).HasMaxLength(10);
        b.Property(x => x.Concepto).HasMaxLength(300);
        b.Property(x => x.PrecioUnitario).HasPrecision(12, 2);
        b.Property(x => x.Subtotal).HasPrecision(12, 2);
        b.HasIndex(x => new { x.NotaVentaId, x.Orden });
    }
}
