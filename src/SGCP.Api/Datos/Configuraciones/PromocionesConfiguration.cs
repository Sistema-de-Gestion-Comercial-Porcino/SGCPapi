using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SGCP.Api.Dominio.Entidades;
namespace SGCP.Api.Datos.Configuraciones;

public class PromocionConfiguration : IEntityTypeConfiguration<Promocion>
{
    public void Configure(EntityTypeBuilder<Promocion> b)
    {
        b.ToTable("Promociones");
        b.HasKey(x => x.Id);
        b.Property(x => x.Tipo).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.Nombre).HasMaxLength(120).IsRequired();
        b.Property(x => x.Codigo).HasMaxLength(30);
        b.Property(x => x.Porcentaje).HasPrecision(5, 2);
        // Un código de cupón no se repite; las ofertas no tienen código.
        b.HasIndex(x => x.Codigo).IsUnique();
        b.HasIndex(x => new { x.Tipo, x.Activa, x.Hasta });
        b.HasOne(x => x.Producto).WithMany().HasForeignKey(x => x.ProductoId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class AvisoDisponibilidadConfiguration : IEntityTypeConfiguration<AvisoDisponibilidad>
{
    public void Configure(EntityTypeBuilder<AvisoDisponibilidad> b)
    {
        b.ToTable("AvisosDisponibilidad");
        b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.ProductoId, x.AvisadoEn });
        b.HasIndex(x => new { x.ClienteId, x.ProductoId });
        b.HasOne(x => x.Producto).WithMany().HasForeignKey(x => x.ProductoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Cliente).WithMany().HasForeignKey(x => x.ClienteId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class SolicitudAtencionConfiguration : IEntityTypeConfiguration<SolicitudAtencion>
{
    public void Configure(EntityTypeBuilder<SolicitudAtencion> b)
    {
        b.ToTable("SolicitudesAtencion");
        b.HasKey(x => x.Id);
        b.Property(x => x.Tema).HasMaxLength(20).IsRequired();
        b.Property(x => x.Mensaje).HasMaxLength(500).IsRequired();
        b.Property(x => x.Respuesta).HasMaxLength(500);
        b.Property(x => x.Estado).HasConversion<string>().HasMaxLength(12);
        b.HasIndex(x => new { x.Estado, x.CreadaEn });
        b.HasIndex(x => x.ClienteId);
        b.HasOne(x => x.Cliente).WithMany().HasForeignKey(x => x.ClienteId).OnDelete(DeleteBehavior.Restrict);
    }
}
