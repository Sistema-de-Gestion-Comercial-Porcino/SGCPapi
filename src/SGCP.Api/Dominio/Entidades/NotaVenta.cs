namespace SGCP.Api.Dominio.Entidades;

/// <summary>
/// Nota de venta: documento comercial sin valor fiscal que acompaña a la mercadería entregada.
/// Los datos del cliente, los conceptos y los precios se copian al emitir; la nota no se edita ni se elimina, se anula.
/// </summary>
public class NotaVenta
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int Numero { get; set; }
    public string Codigo { get; set; } = string.Empty;
    public Guid PedidoId { get; set; }
    public Guid ClienteId { get; set; }
    public string NombreCliente { get; set; } = string.Empty;
    public string DocumentoCliente { get; set; } = string.Empty;
    public string DireccionCliente { get; set; } = string.Empty;
    public DateTime Fecha { get; set; }
    public decimal Total { get; set; }
    public Guid EmitidaPorId { get; set; }
    public bool Anulada { get; set; }
    public string MotivoAnulacion { get; set; } = string.Empty;
    public DateTime? AnuladaEn { get; set; }
    public Guid? AnuladaPorId { get; set; }

    public ICollection<NotaVentaLinea> Lineas { get; set; } = new List<NotaVentaLinea>();
}
