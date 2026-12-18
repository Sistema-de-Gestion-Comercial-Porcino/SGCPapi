using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SGCP.Api.Dominio.Entidades;

namespace SGCP.Api.Datos.Configuraciones;

public class NotaVentaConfiguration : IEntityTypeConfiguration<NotaVenta>
{
    public void Configure(EntityTypeBuilder<NotaVenta> b)
    {
        b.ToTable("NotasVenta");
        b.HasKey(x => x.Id);
        b.Property(x => x.Codigo).HasMaxLength(20).IsRequired();
        b.Property(x => x.NombreCliente).HasMaxLength(200);
        b.Property(x => x.DocumentoCliente).HasMaxLength(40);
        b.Property(x => x.DireccionCliente).HasMaxLength(300);
        b.Property(x => x.Total).HasPrecision(12, 2);
        b.Property(x => x.Condicion).HasMaxLength(20);
        b.Property(x => x.PagadoAlEmitir).HasPrecision(12, 2);
        b.Property(x => x.SaldoAlEmitir).HasPrecision(12, 2);
        b.Property(x => x.MotivoAnulacion).HasMaxLength(1000);
        b.HasIndex(x => x.Numero).IsUnique();
        b.HasIndex(x => x.Codigo).IsUnique();
        b.HasIndex(x => new { x.PedidoId, x.Anulada });
        b.HasIndex(x => new { x.ClienteId, x.Fecha });
        b.HasOne<Pedido>().WithMany().HasForeignKey(x => x.PedidoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Cliente>().WithMany().HasForeignKey(x => x.ClienteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.EmitidaPorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.AnuladaPorId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lineas).WithOne().HasForeignKey(x => x.NotaVentaId).OnDelete(DeleteBehavior.Cascade);
    }
}
