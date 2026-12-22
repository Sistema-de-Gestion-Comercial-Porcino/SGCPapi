using SGCP.Api.Dominio;
using SGCP.Api.Dominio.Enumeraciones;
namespace SGCP.Api.Dominio.Entidades;

public class Pedido : IEliminable
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Codigo { get; set; } = string.Empty;
    public DateTime Fecha { get; set; }
    public DateTime FechaComprometida { get; set; }
    public EstadoComercial EstadoComercial { get; set; } = EstadoComercial.CONFIRMADO;
    public EstadoPreparacion EstadoPreparacion { get; set; } = EstadoPreparacion.PENDIENTE;
    public FormaPago CondicionPago { get; set; }
    public decimal CostoEstimadoConfirmado { get; set; }
    public decimal MargenEstimadoConfirmado { get; set; }
    /// <summary>Sprint 6 · Porcentaje de descuento por fidelidad aplicado al confirmar (0 = sin descuento).</summary>
    public decimal DescuentoFidelidad { get; set; }
    /// <summary>Sprint 6 · Porcentaje del cupón aplicado al confirmar (0 = sin cupón). Un pedido lleva un solo descuento.</summary>
    public decimal DescuentoCupon { get; set; }
    public Guid? CuponId { get; set; }
    /// <summary>Sprint 6 · Código de seguimiento para el cliente (enlace público, sin sesión). Al azar, no se adivina como el PED-…;
    /// null solo en pedidos anteriores hasta que el arranque se lo asigna.</summary>
    public string? CodigoSeguimiento { get; set; }
    public string MotivoCancelacion { get; set; } = string.Empty;
    public Guid ClienteId { get; set; }
    public Guid CotizacionId { get; set; }

    public Cliente Cliente { get; set; } = null!;
    public Cotizacion Cotizacion { get; set; } = null!;
    public ICollection<DetallePedido> Detalles { get; set; } = new List<DetallePedido>();

    public DateTime? EliminadoEn { get; set; }
    public Guid? EliminadoPorId { get; set; }
    public string MotivoEliminacion { get; set; } = string.Empty;
}
