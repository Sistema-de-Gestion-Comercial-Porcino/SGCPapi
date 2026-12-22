using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SGCP.Api.Dominio.Entidades;
namespace SGCP.Api.Datos.Configuraciones;

public class FotoProductoConfiguration : IEntityTypeConfiguration<FotoProducto>
{
    public void Configure(EntityTypeBuilder<FotoProducto> b)
    {
        b.ToTable("FotosProducto");
        b.HasKey(x => x.Id);
        b.Property(x => x.Tipo).HasMaxLength(20).IsRequired();
        b.Property(x => x.Datos).IsRequired();
        b.HasIndex(x => new { x.ProductoId, x.Orden });
        b.HasIndex(x => x.ClaveUnica).IsUnique();
        b.HasOne<Producto>().WithMany().HasForeignKey(x => x.ProductoId).OnDelete(DeleteBehavior.Cascade);
    }
}
