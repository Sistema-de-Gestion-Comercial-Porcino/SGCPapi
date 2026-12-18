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
    /// <summary>Cómo se vendió, copiado al emitir (CONTADO o CREDITO_ACORDADO). Vacío en las notas emitidas antes del Sprint 6.
    /// Una venta al crédito también lleva nota: la venta ocurre al entregar, aunque el dinero llegue después.</summary>
    public string? Condicion { get; set; }
    /// <summary>Fecha en que vence el crédito, si la venta fue al crédito.</summary>
    public DateTime? Vencimiento { get; set; }
    /// <summary>Lo que el cliente había pagado al emitirse la nota (a cuenta) y lo que quedó debiendo.</summary>
    public decimal? PagadoAlEmitir { get; set; }
    public decimal? SaldoAlEmitir { get; set; }
    public Guid EmitidaPorId { get; set; }
    public bool Anulada { get; set; }
    public string MotivoAnulacion { get; set; } = string.Empty;
    public DateTime? AnuladaEn { get; set; }
    public Guid? AnuladaPorId { get; set; }

    public ICollection<NotaVentaLinea> Lineas { get; set; } = new List<NotaVentaLinea>();
}
