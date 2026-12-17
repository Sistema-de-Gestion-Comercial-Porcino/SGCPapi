namespace SGCP.Api.Comun;

/// <summary>Parámetros de negocio fijos que se aplican en varias reglas (observaciones de la defensa, Sprint 6).</summary>
public static class ReglasNegocio
{
    /// <summary>Diferencia admitida entre el peso pedido y el peso real reservado en productos por kg o g: ±5 %.
    /// Dentro de ese margen la línea se da por completa y se cobra el peso real.</summary>
    public const decimal ToleranciaPeso = 0.05m;

    /// <summary>Garantía mínima para vender a crédito: 30 % del crédito autorizado.</summary>
    public const decimal GarantiaMinimaCredito = 0.30m;

    public static bool PorPeso(string unidad) => unidad is "kg" or "g";

    /// <summary>Máximo que se puede reservar para una línea: la cantidad pedida, o hasta 5 % más si se vende por peso.</summary>
    public static decimal MaximoReservable(decimal cantidad, string unidad) =>
        PorPeso(unidad) ? decimal.Round(cantidad * (1 + ToleranciaPeso), 3, MidpointRounding.ToZero) : cantidad;

    /// <summary>Mínimo reservado con el que la línea se da por completa: la cantidad pedida, o 5 % menos si se vende por peso.</summary>
    public static decimal MinimoCompleto(decimal cantidad, string unidad) =>
        PorPeso(unidad) ? decimal.Round(cantidad * (1 - ToleranciaPeso), 3, MidpointRounding.AwayFromZero) : cantidad;
}
