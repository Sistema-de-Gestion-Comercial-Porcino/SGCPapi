using SGCP.Api.Dominio;
using SGCP.Api.Dominio.Enumeraciones;

namespace SGCP.Api.Dominio.Entidades;

public class ControlFrio : IEliminable
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? EntregaId
    {
        get; set;
    }
    public Guid? LoteId
    {
        get; set;
    }
    public Guid ResponsableId
    {
        get; set;
    }
    public string Unidad { get; set; } = "°C";
    public decimal Temperatura
    {
        get; set;
    }
    public string Ubicacion { get; set; } = string.Empty;
    /// <summary>Cámara controlada; nula en lecturas anteriores a la gestión de cámaras (esas conservan el texto).</summary>
    public Guid? CamaraId
    {
        get; set;
    }
    public EvaluacionFrio Evaluacion
    {
        get; set;
    }
    public string Observacion { get; set; } = string.Empty;
    public DateTime Fecha
    {
        get; set;
    }
    /// <summary>Desde cuándo la cámara o el lote estuvo fuera de temperatura, según la investigación del responsable.
    /// Solo los consumos y movimientos posteriores a esta hora quedan comprometidos.</summary>
    public DateTime? InicioFalla
    {
        get; set;
    }

    public DateTime? EliminadoEn { get; set; }
    public Guid? EliminadoPorId { get; set; }
    public string MotivoEliminacion { get; set; } = string.Empty;
}
