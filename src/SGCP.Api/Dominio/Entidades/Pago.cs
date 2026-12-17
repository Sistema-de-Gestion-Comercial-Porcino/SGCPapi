using SGCP.Api.Dominio;
using SGCP.Api.Dominio.Enumeraciones;

namespace SGCP.Api.Dominio.Entidades;

public class Pago : IEliminable
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClienteId
    {
        get; set;
    }
    /// <summary>Número del pago que pone el sistema (REC-001, REC-002…). Es el número del recibo. Los pagos anteriores al
    /// Sprint 6 conservan la referencia que se escribió a mano.</summary>
    public string ReferenciaUnica { get; set; } = string.Empty;
    /// <summary>Comprobante de afuera, si lo hay: número de transferencia, código del QR o número de cheque. Opcional.</summary>
    public string Comprobante { get; set; } = string.Empty;
    /// <summary>Clave que manda la pantalla con cada formulario: si el mismo envío llega dos veces (doble clic, reintento),
    /// se devuelve el pago ya registrado en lugar de cobrar dos veces.</summary>
    public Guid? ClaveOperacion { get; set; }
    public decimal Importe
    {
        get; set;
    }
    public DateTime Fecha
    {
        get; set;
    }
    public string Medio { get; set; } = string.Empty;
    public TipoPago Tipo
    {
        get; set;
    }
    public Guid ResponsableId
    {
        get; set;
    }
    public bool Anulado
    {
        get; set;
    }
    public string MotivoAnulacion { get; set; } = string.Empty;

    public DateTime? EliminadoEn { get; set; }
    public Guid? EliminadoPorId { get; set; }
    public string MotivoEliminacion { get; set; } = string.Empty;
}
