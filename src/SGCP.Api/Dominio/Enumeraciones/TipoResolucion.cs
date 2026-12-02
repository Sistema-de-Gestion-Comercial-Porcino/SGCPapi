namespace SGCP.Api.Dominio.Enumeraciones;

/// <summary>H-04 · Qué se acordó con el cliente al resolver una entrega observada o un pedido despachado.
/// Reponer mercadería no está aquí: se registra como un pedido nuevo.</summary>
public enum TipoResolucion
{
    /// <summary>El cliente acepta lo entregado tal cual; la deuda no cambia.</summary>
    ACEPTAR,
    /// <summary>Se descuenta un importe de la deuda del pedido (cargo AJUSTE negativo).</summary>
    DESCONTAR,
    /// <summary>Se anula el cargo de un producto del pedido.</summary>
    ANULAR_CARGO
}
