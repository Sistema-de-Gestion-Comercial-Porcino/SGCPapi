using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SGCP.Api.Dominio.Entidades;
namespace SGCP.Api.Datos.Configuraciones;

public class TipoClienteConfiguration : IEntityTypeConfiguration<TipoCliente>
{
    public void Configure(EntityTypeBuilder<TipoCliente> b)
    {
        b.ToTable("TiposCliente");
        b.HasKey(x => x.Id);
        b.Property(x => x.Nombre).HasMaxLength(60).IsRequired();
        b.Property(x => x.Descripcion).HasMaxLength(250);
        b.HasIndex(x => x.Nombre).IsUnique();
    }
}

public class InvitacionPortalConfiguration : IEntityTypeConfiguration<InvitacionPortal>
{
    public void Configure(EntityTypeBuilder<InvitacionPortal> b)
    {
        b.ToTable("InvitacionesPortal");
        b.HasKey(x => x.Id);
        b.Property(x => x.CodigoHash).HasMaxLength(64).IsRequired();
        b.HasIndex(x => new { x.ClienteId, x.UsadaEn });
        b.HasOne<Cliente>().WithMany().HasForeignKey(x => x.ClienteId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.CreadaPorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.UsuarioId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.UsadaEn).IsConcurrencyToken();
    }
}
