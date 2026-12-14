using SGCP.Api.Dominio;
using SGCP.Api.Dominio.Enumeraciones;

namespace SGCP.Api.Dominio.Entidades;

public class ControlSanitario : IEliminable
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AnimalId
    {
        get; set;
    }
    public ResultadoSanitario Resultado
    {
        get; set;
    }
    public string Observacion { get; set; } = string.Empty;
    public Guid ResponsableId
    {
        get; set;
    }
    public DateTime Fecha
    {
        get; set;
    }

    public DateTime? EliminadoEn { get; set; }
    public Guid? EliminadoPorId { get; set; }
    public string MotivoEliminacion { get; set; } = string.Empty;
}
