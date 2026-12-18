namespace SGCP.Api.Dominio.Entidades;

/// <summary>Invitación para que un cliente registrado por el personal active su cuenta del portal. Se entrega un código
/// de un solo uso (por WhatsApp o en persona); se guarda solo su huella. Vence a los 7 días y se anula tras 5 intentos fallidos.</summary>
public class InvitacionPortal
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClienteId { get; set; }
    public string CodigoHash { get; set; } = string.Empty;
    public DateTime CreadaEn { get; set; }
    public DateTime ExpiraEn { get; set; }
    public DateTime? UsadaEn { get; set; }
    public bool Anulada { get; set; }
    public int IntentosFallidos { get; set; }
    public Guid CreadaPorId { get; set; }
    public Guid? UsuarioId { get; set; }
}
