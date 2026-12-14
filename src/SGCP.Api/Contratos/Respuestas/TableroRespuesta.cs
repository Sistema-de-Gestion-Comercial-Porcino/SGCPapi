using System.Text.Json.Serialization;

namespace SGCP.Api.Contratos.Respuestas;

public record ImporteMedio(string Medio, decimal Importe);
public record CobradoTablero(decimal Hoy, IReadOnlyList<ImporteMedio> Medios, decimal Entradas = 0, decimal Devoluciones = 0);
public record VendidoTablero(decimal Hoy, decimal RetiroLocal, decimal Domicilio, decimal SinEntrega, int Pedidos);
public record SaldoTablero(decimal Total, decimal Vencido, int Clientes, int ClientesVencidos);
public record SenasTablero(decimal Hoy, int Cantidad, int SinResolver);
public record PuntoTablero(DateOnly Fecha, decimal? Cobrado, decimal? Vendido);
public record EstadoTablero(string Estado, int Cantidad);
public record ClienteSaldoTablero(string Nombre, decimal Saldo, int DiasAtraso);
public record RepartidorTablero(string Nombre, int Entregadas, int Pendientes, int Observadas);
public record InventarioTablero(decimal KgDisponibles, decimal UnidadesDisponibles, int LotesConStock, int LotesBloqueados);
public record OperacionTablero(int? PedidosHoy, int? SinPreparar, int? EntregasPendientes, int? EntregasObservadas);
public record AlertaTablero(string Tipo, string Gravedad, string Titulo, string Detalle, string Ruta);

public class TableroRespuesta
{
    public DateOnly Hoy { get; init; }
    public DateOnly Desde { get; init; }
    public DateOnly Hasta { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)] public CobradoTablero? Cobrado { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)] public VendidoTablero? Vendido { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)] public SaldoTablero? PorCobrar { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)] public SenasTablero? Senas { get; init; }
    public OperacionTablero Operacion { get; init; } = new(null, null, null, null);
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)] public InventarioTablero? Inventario { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)] public IReadOnlyList<PuntoTablero>? Serie { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)] public IReadOnlyList<EstadoTablero>? PedidosPorEstado { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)] public IReadOnlyList<ClienteSaldoTablero>? ClientesConSaldo { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)] public IReadOnlyList<RepartidorTablero>? EntregasPorRepartidor { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)] public IReadOnlyList<AlertaTablero>? Alertas { get; init; }
    public bool CamarasDisponibles { get; init; }
}
