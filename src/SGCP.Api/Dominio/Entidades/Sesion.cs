using SGCP.Api.Dominio.Enumeraciones;
namespace SGCP.Api.Dominio.Entidades;

public class Sesion
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime Inicio { get; set; }
    public DateTime Expira { get; set; }
    public bool Revocada { get; set; }
    /// <summary>Sprint 6 · Navegador y sistema desde donde se inició, para que el usuario reconozca sus sesiones.</summary>
    public string Dispositivo { get; set; } = string.Empty;
    public Guid UsuarioId { get; set; }

    public Usuario Usuario { get; set; } = null!;
}
