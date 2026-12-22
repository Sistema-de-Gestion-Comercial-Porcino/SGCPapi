using SGCP.Api.Dominio.Enumeraciones;
namespace SGCP.Api.Dominio.Entidades;

/// <summary>
/// Sprint 6 · Un comprador pide que lo atiendan: una duda, un pedido grande o un reclamo. Queda pendiente hasta que alguien
/// del equipo la atiende y anota qué se hizo; el comprador ve la respuesta en su cuenta.
/// </summary>
public class SolicitudAtencion
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClienteId { get; set; }
    /// <summary>CONSULTA, PEDIDO_GRANDE, RECLAMO u OTRO.</summary>
    public string Tema { get; set; } = string.Empty;
    public string Mensaje { get; set; } = string.Empty;
    /// <summary>Si prefiere que lo llamen en vez de escribirle por WhatsApp.</summary>
    public bool PrefiereLlamada { get; set; }
    public EstadoAtencion Estado { get; set; } = EstadoAtencion.PENDIENTE;
    public DateTime CreadaEn { get; set; }
    public DateTime? AtendidaEn { get; set; }
    public Guid? AtendidaPorId { get; set; }
    public string Respuesta { get; set; } = string.Empty;

    public Cliente Cliente { get; set; } = null!;
}
