using SGCP.Api.Dominio;
using SGCP.Api.Dominio.Enumeraciones;
namespace SGCP.Api.Dominio.Entidades;

public class Producto : IEliminable
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Codigo { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public string Presentacion { get; set; } = string.Empty;
    public string UnidadVenta { get; set; } = string.Empty;
    public string Descripcion { get; set; } = string.Empty;
    public bool Activo { get; set; } = true;
    public DateTime FechaAlta { get; set; }
    public Guid ClasificacionProductoId { get; set; }
    /// <summary>Por debajo de esta cantidad disponible (en la unidad de venta) el producto aparece en «Stock bajo». Vacío: sin aviso.</summary>
    public decimal? StockMinimo { get; set; }
    /// <summary>Sprint 6 · Sube en 1 con cada cambio de los datos del producto. Quien edita (la web o la app sin señal)
    /// manda la versión que vio: si no coincide, alguien lo cambió mientras tanto y no se pisa su cambio.</summary>
    public int Version { get; set; } = 1;
    public DateTime? ModificadoEn { get; set; }
    public Guid? ModificadoPorId { get; set; }

    public ClasificacionProducto ClasificacionProducto { get; set; } = null!;
    public ICollection<PrecioProducto> Precios { get; set; } = new List<PrecioProducto>();

    public DateTime? EliminadoEn { get; set; }
    public Guid? EliminadoPorId { get; set; }
    public string MotivoEliminacion { get; set; } = string.Empty;
}
