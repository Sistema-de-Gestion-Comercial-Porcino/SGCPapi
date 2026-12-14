using SGCP.Api.Dominio;
using SGCP.Api.Dominio.Enumeraciones;

namespace SGCP.Api.Dominio.Entidades;

public class Sena : IEliminable
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PagoId
    {
        get; set;
    }
    public Guid PedidoId
    {
        get; set;
    }
    public string AcuerdoResolucion { get; set; } = string.Empty;
    public DateTime? ResueltaEn
    {
        get; set;
    }

    public DateTime? EliminadoEn { get; set; }
    public Guid? EliminadoPorId { get; set; }
    public string MotivoEliminacion { get; set; } = string.Empty;
    public decimal? ImporteDevuelto { get; set; }
    public DateTime? FechaDevolucion { get; set; }
    public string? MedioDevolucion { get; set; }
    public string? ReferenciaDevolucion { get; set; }
    public Guid? ResponsableDevolucionId { get; set; }
}
