using SGCP.Api.Dominio;
using SGCP.Api.Dominio.Enumeraciones;
namespace SGCP.Api.Dominio.Entidades;

public class PrecioProducto : IEliminable
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public decimal CostoReferencia { get; set; }
    public decimal PrecioVenta { get; set; }
    public DateTime VigenteDesde { get; set; }
    public DateTime? VigenteHasta { get; set; }
    public Guid ProductoId { get; set; }
    /// <summary>Sprint 6 · Cuándo llegó al servidor y quién lo registró. Un precio rige desde que llega, nunca hacia atrás.</summary>
    public DateTime? RegistradoEn { get; set; }
    public Guid? RegistradoPorId { get; set; }
    /// <summary>Sprint 6 · Cuándo se escribió en la app sin señal (hora del teléfono); vacío si se registró con conexión.</summary>
    public DateTime? EscritoEn { get; set; }

    public Producto Producto { get; set; } = null!;

    public DateTime? EliminadoEn { get; set; }
    public Guid? EliminadoPorId { get; set; }
    public string MotivoEliminacion { get; set; } = string.Empty;
}
