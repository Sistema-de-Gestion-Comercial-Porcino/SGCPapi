namespace SGCP.Api.Comun;

public static class HoraBolivia
{
    public static DateOnly Dia(DateTime utc) => DateOnly.FromDateTime(DateTime.SpecifyKind(utc, DateTimeKind.Utc).AddHours(-4));
    public static DateTime InicioUtc(DateOnly dia) => DateTime.SpecifyKind(dia.ToDateTime(TimeOnly.MinValue).AddHours(4), DateTimeKind.Utc);
    public static (DateTime Desde, DateTime Hasta) RangoUtc(DateOnly desde, DateOnly hasta) => (InicioUtc(desde), InicioUtc(hasta.AddDays(1)));
    public static DateTime Local(DateTime utc) => DateTime.SpecifyKind(utc, DateTimeKind.Utc).AddHours(-4);
}
