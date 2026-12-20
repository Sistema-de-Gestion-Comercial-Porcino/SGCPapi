using SGCP.Api.Dominio.Enumeraciones;
namespace SGCP.Api.Dominio.Entidades;

public class DetallePedido
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public decimal CantidadSolicitada { get; set; }
    public decimal CantidadConfirmada { get; set; }
    /// <summary>Cantidad comercial acordada con el cliente. La tolerancia de peso se mide sobre ella: el peso real reservado
    /// cambia la confirmada (lo que se cobra), no la acordada. Solo la cambia un ajuste del pedido con el cliente.</summary>
    public decimal CantidadAcordada { get; set; }
    public string Unidad { get; set; } = string.Empty;
    public decimal PrecioAcordado { get; set; }
    /// <summary>Sprint 6 · Porcentaje de la oferta del producto aplicado al confirmar (0 = sin oferta).</summary>
    public decimal DescuentoOferta { get; set; }
    public decimal CostoReferenciaAcordado { get; set; }
    public EstadoDetalle Estado { get; set; } = EstadoDetalle.PENDIENTE;
    public Guid PedidoId { get; set; }
    public Guid ProductoId { get; set; }

    public Pedido Pedido { get; set; } = null!;
    public Producto Producto { get; set; } = null!;
}
