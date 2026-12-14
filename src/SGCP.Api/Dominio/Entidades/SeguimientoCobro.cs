using SGCP.Api.Dominio;
using SGCP.Api.Dominio.Enumeraciones;

namespace SGCP.Api.Dominio.Entidades;

public class SeguimientoCobro : IEliminable
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CondicionPagoId
    {
        get; set;
    }
    public DateTime? FechaGestion
    {
        get; set;
    }
    public string Resultado { get; set; } = string.Empty;
    public DateTime ProximaFecha
    {
        get; set;
    }
    public EstadoSeguimiento Estado
    {
        get; set;
    }

    public DateTime? EliminadoEn { get; set; }
    public Guid? EliminadoPorId { get; set; }
    public string MotivoEliminacion { get; set; } = string.Empty;
}
