namespace SGCP.Api.Dominio;

/// <summary>
/// Registro que se puede eliminar. Si nada lo referencia se borra de la base (borrado físico); si tiene historial
/// se marca con estas tres columnas (borrado lógico): deja de aparecer en los listados y no se usa en operaciones
/// nuevas, pero los pedidos, saldos y reportes viejos lo siguen mostrando. Se restaura desde la papelera.
/// </summary>
public interface IEliminable
{
    /// <summary>Momento UTC de la eliminación lógica; null mientras el registro está vigente.</summary>
    DateTime? EliminadoEn { get; set; }
    /// <summary>Cuenta que lo eliminó.</summary>
    Guid? EliminadoPorId { get; set; }
    /// <summary>Motivo escrito al eliminar (hasta 1000 caracteres); vacío si está vigente.</summary>
    string MotivoEliminacion { get; set; }
}
