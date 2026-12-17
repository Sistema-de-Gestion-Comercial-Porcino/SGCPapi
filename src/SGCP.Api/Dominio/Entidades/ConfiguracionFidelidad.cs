namespace SGCP.Api.Dominio.Entidades;

/// <summary>Sprint 6 · Regla del descuento por fidelidad (observación de la defensa: «descuento a los clientes más antiguos»).
/// Hay una sola fila (Id 1). Un cliente es fiel cuando compra hace al menos <see cref="MesesAntiguedad"/> meses y tiene al
/// menos <see cref="PedidosMinimos"/> pedidos anteriores no cancelados.</summary>
public class ConfiguracionFidelidad
{
    public const int Unica = 1;
    public int Id { get; set; } = Unica;
    public bool Activa { get; set; } = true;
    public int MesesAntiguedad { get; set; } = 6;
    public int PedidosMinimos { get; set; } = 5;
    /// <summary>Porcentaje que se descuenta de los productos del pedido (5 = 5 %).</summary>
    public decimal Porcentaje { get; set; } = 5;
    public DateTime? ActualizadaEn { get; set; }
    public Guid? ActualizadaPorId { get; set; }
}
