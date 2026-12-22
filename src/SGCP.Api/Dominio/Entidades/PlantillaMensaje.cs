namespace SGCP.Api.Dominio.Entidades;

/// <summary>
/// Sprint 6 · Texto de un mensaje de WhatsApp que el negocio cambió (aviso del pedido, cobro, «volvió lo que esperabas»…).
/// Solo se guardan las plantillas cambiadas: las demás usan el texto de fábrica del catálogo de <c>ServicioPlantillas</c>.
/// </summary>
public class PlantillaMensaje
{
    public string Clave { get; set; } = string.Empty;
    public string Texto { get; set; } = string.Empty;
    public DateTime ActualizadaEn { get; set; }
    public Guid? ActualizadaPorId { get; set; }
}

/// <summary>
/// Sprint 6 · Registro de un mensaje enviado (o que se decidió no enviar) a un cliente. Con él, «Por avisar» sabe a quién ya
/// se le avisó. Hoy el envío lo hace la persona desde su WhatsApp (canal ENLACE); el registro sirve igual para un envío
/// automático futuro.
/// </summary>
public class MensajeEnviado
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Clave { get; set; } = string.Empty;
    /// <summary>De qué se avisó: la entrega y su estado, el pedido cobrado, el aviso de disponibilidad o el cliente.</summary>
    public string Referencia { get; set; } = string.Empty;
    public Guid? ClienteId { get; set; }
    /// <summary>ENLACE: se abrió WhatsApp con el mensaje. OMITIDO: se quitó de la lista sin enviar.</summary>
    public string Canal { get; set; } = string.Empty;
    public DateTime EnviadoEn { get; set; }
    public Guid EnviadoPorId { get; set; }
}
