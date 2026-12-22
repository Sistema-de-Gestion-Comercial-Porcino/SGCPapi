using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SGCP.Api.Dominio.Entidades;
namespace SGCP.Api.Datos.Configuraciones;

public class CambioCatalogoConfiguration : IEntityTypeConfiguration<CambioCatalogo>
{
    public void Configure(EntityTypeBuilder<CambioCatalogo> b)
    {
        b.ToTable("CambiosCatalogo");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Tipo).HasMaxLength(10).IsRequired();
        b.Property(x => x.Resumen).HasMaxLength(400).IsRequired();
        b.HasIndex(x => new { x.ProductoId, x.RecibidoEn });
        b.HasOne<Producto>().WithMany().HasForeignKey(x => x.ProductoId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.AutorId).OnDelete(DeleteBehavior.Restrict);
    }
}
