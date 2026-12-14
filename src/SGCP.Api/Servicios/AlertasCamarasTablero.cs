using SGCP.Api.Contratos.Respuestas;

namespace SGCP.Api.Servicios;

/// <summary>Contrato de integración con S-E: las capacidades y rangos pertenecen a la gestión de cámaras.</summary>
public interface IAlertasCamarasTablero
{
    Task<(bool Disponible, IReadOnlyList<AlertaTablero> Alertas)> Consultar(CancellationToken cancelacion);
}

/// <summary>La versión actual de main todavía no contiene Camara ni FueraDeRango. No deducir rangos del texto libre.</summary>
public class AlertasCamarasTableroPendientes : IAlertasCamarasTablero
{
    public Task<(bool Disponible, IReadOnlyList<AlertaTablero> Alertas)> Consultar(CancellationToken cancelacion) =>
        Task.FromResult<(bool, IReadOnlyList<AlertaTablero>)>((false, []));
}
