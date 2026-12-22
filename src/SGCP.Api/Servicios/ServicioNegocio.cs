using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Seguridad;

namespace SGCP.Api.Servicios;

public record MesNegocio(string Mes, string Nombre, decimal Vendido, decimal Cobrado, int Pedidos, int Clientes);
public record ProductoVendido(Guid ProductoId, string Producto, string Unidad, decimal Cantidad, decimal Importe, int Pedidos);
public record ClienteDestacado(Guid ClienteId, string Cliente, string Telefono, decimal Importe, int Pedidos, DateTime UltimaCompra);
public record ProductoQuieto(Guid ProductoId, string Producto, string Unidad, decimal Stock, DateTime? UltimaVenta, DateTime EnStockDesde);
public record ResumenMes(string Mes, string Nombre, bool EnCurso, decimal Vendido, int Pedidos, decimal Cobrado, string Comparado,
    decimal VendidoAnterior, decimal? Variacion, string Texto);
public record NegocioRespuesta(IReadOnlyList<MesNegocio> Meses, ResumenMes Resumen, decimal PorCobrar, decimal PorCobrarVencido, int Dias,
    IReadOnlyList<ProductoVendido> MasVendidos, IReadOnlyList<ClienteDestacado> MejoresClientes, IReadOnlyList<ProductoQuieto> SinMovimiento);

/// <summary>
/// Sprint 6 · «Cómo va tu negocio»: lo vendido y lo cobrado en los últimos 12 meses, lo que más se vende, los mejores clientes,
/// lo que no se mueve hace 60 días y el resumen de un mes listo para enviar por WhatsApp. Vendido es lo cobrable de los pedidos
/// no cancelados (productos, servicios y ajustes, con los descuentos), por la fecha del cargo; cobrado, los pagos menos las
/// señas devueltas.
/// </summary>
public class ServicioNegocio(SgcpContext db, ActorActual actor, ServicioFinanzas finanzas, ServicioPlantillas plantillas, TimeProvider reloj)
{
    public const int DiasSinMovimiento = 60;
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-BO");

    public async Task<NegocioRespuesta> Consultar(string? mes, int dias = 30, CancellationToken ct = default)
    {
        if (actor.Comprador)
            throw new ReglaException("SIN_PERMISO", "Tu cuenta de comprador dispone de su resumen personal.", 403);
        if (dias is < 7 or > 365)
            throw ReglaException.EnCampo("DIAS_INVALIDOS", "El período va de 7 a 365 días.", "Dias", dias);
        var ahora = reloj.GetUtcNow().UtcDateTime;
        var hoy = HoraBolivia.Dia(ahora);
        var esteMes = new DateOnly(hoy.Year, hoy.Month, 1);
        var meses = Enumerable.Range(0, 12).Select(i => esteMes.AddMonths(i - 11)).ToList();
        var elegido = esteMes;
        if (!string.IsNullOrWhiteSpace(mes))
        {
            if (!DateOnly.TryParseExact(mes + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out elegido) || !meses.Contains(elegido))
                throw ReglaException.EnCampo("MES_INVALIDO", "Elige uno de los últimos 12 meses.", "Mes", mes);
        }
        // Un mes antes del primero, para comparar el primero con el anterior.
        var inicio = HoraBolivia.InicioUtc(meses[0].AddMonths(-1));
        var inicioPeriodo = ahora.AddDays(-dias);
        if (inicioPeriodo < inicio)
            inicio = inicioPeriodo;

        var cargos = await (from c in db.Cargos.AsNoTracking()
                            join p in db.Pedidos.AsNoTracking() on c.PedidoId equals p.Id
                            where !c.Anulado && c.EliminadoEn == null && p.EliminadoEn == null && p.EstadoComercial != EstadoComercial.CANCELADO && c.Fecha >= inicio
                            select new { c.Fecha, c.Importe, c.Tipo, c.DetallePedidoId, c.PedidoId, p.ClienteId }).ToListAsync(ct);
        var pedidos = await db.Pedidos.AsNoTracking().Where(x => x.EliminadoEn == null && x.EstadoComercial != EstadoComercial.CANCELADO && x.Fecha >= inicio)
            .Select(x => new { x.Fecha, x.ClienteId }).ToListAsync(ct);
        var pagos = await db.Pagos.AsNoTracking().Where(x => !x.Anulado && x.EliminadoEn == null && x.Fecha >= inicio)
            .Select(x => new { x.Fecha, x.Importe }).ToListAsync(ct);
        var devueltas = await db.Senas.AsNoTracking().Where(x => x.ImporteDevuelto != null && x.FechaDevolucion != null && x.FechaDevolucion >= inicio)
            .Select(x => new { Fecha = x.FechaDevolucion!.Value, Importe = x.ImporteDevuelto!.Value }).ToListAsync(ct);

        decimal Vendido(DateTime desde, DateTime hasta) => cargos.Where(x => x.Fecha >= desde && x.Fecha < hasta).Sum(x => x.Importe);
        decimal Cobrado(DateTime desde, DateTime hasta) => pagos.Where(x => x.Fecha >= desde && x.Fecha < hasta).Sum(x => x.Importe)
            - devueltas.Where(x => x.Fecha >= desde && x.Fecha < hasta).Sum(x => x.Importe);
        (DateTime, DateTime) Rango(DateOnly m) => (HoraBolivia.InicioUtc(m), HoraBolivia.InicioUtc(m.AddMonths(1)));

        var lista = meses.Select(m =>
        {
            var (d, h) = Rango(m);
            var delMes = pedidos.Where(x => x.Fecha >= d && x.Fecha < h).ToList();
            return new MesNegocio(m.ToString("yyyy-MM"), m.ToString("MMM yyyy", Es).Replace(".", ""), Vendido(d, h), Cobrado(d, h), delMes.Count,
                delMes.Select(x => x.ClienteId).Distinct().Count());
        }).ToList();

        // Productos y clientes de un rango: lo cobrable de cada producto (sin el descuento del pedido) y lo de cada cliente.
        var detallesIds = cargos.Where(x => x.Tipo == TipoCargo.PRODUCTO && x.DetallePedidoId != null).Select(x => x.DetallePedidoId!.Value).Distinct().ToList();
        var detalles = await db.DetallesPedido.AsNoTracking().Where(x => detallesIds.Contains(x.Id))
            .Select(x => new { x.Id, x.ProductoId, x.CantidadConfirmada, x.Unidad, x.Producto.Nombre }).ToDictionaryAsync(x => x.Id, ct);
        List<ProductoVendido> MasVendidos(DateTime desde, DateTime hasta, int cuantos) => cargos
            .Where(x => x.Fecha >= desde && x.Fecha < hasta && x.Tipo == TipoCargo.PRODUCTO && x.DetallePedidoId is Guid id && detalles.ContainsKey(id))
            .GroupBy(x => detalles[x.DetallePedidoId!.Value].ProductoId)
            .Select(g =>
            {
                var propios = g.Select(x => detalles[x.DetallePedidoId!.Value]).DistinctBy(x => x.Id).ToList();
                return new ProductoVendido(g.Key, propios[0].Nombre, propios[0].Unidad, propios.Sum(x => x.CantidadConfirmada), g.Sum(x => x.Importe),
                    g.Select(x => x.PedidoId).Distinct().Count());
            })
            .Where(x => x.Importe > 0).OrderByDescending(x => x.Importe).ThenBy(x => x.Producto).Take(cuantos).ToList();
        var nombres = await db.Clientes.AsNoTracking().Where(x => cargos.Select(c => c.ClienteId).Distinct().Contains(x.Id))
            .Select(x => new { x.Id, x.Nombre, x.Telefono }).ToDictionaryAsync(x => x.Id, ct);
        List<ClienteDestacado> MejoresClientes(DateTime desde, DateTime hasta, int cuantos) => cargos
            .Where(x => x.Fecha >= desde && x.Fecha < hasta && nombres.ContainsKey(x.ClienteId))
            .GroupBy(x => x.ClienteId)
            .Select(g => new ClienteDestacado(g.Key, nombres[g.Key].Nombre, nombres[g.Key].Telefono, g.Sum(x => x.Importe), g.Select(x => x.PedidoId).Distinct().Count(), g.Max(x => x.Fecha)))
            .Where(x => x.Importe > 0).OrderByDescending(x => x.Importe).ThenBy(x => x.Cliente).Take(cuantos).ToList();

        var quietos = await SinMovimiento(ahora, ct);

        // Resumen del mes elegido: el mes en curso se compara con los mismos días del anterior.
        var enCurso = elegido == esteMes;
        var (rd, rh) = Rango(elegido);
        if (enCurso)
            rh = ahora;
        var anterior = elegido.AddMonths(-1);
        var (ad, ah) = Rango(anterior);
        if (enCurso)
            ah = HoraBolivia.InicioUtc(anterior.AddDays(Math.Min(hoy.Day, DateTime.DaysInMonth(anterior.Year, anterior.Month))));
        var vendido = Vendido(rd, rh);
        var vendidoAnterior = Vendido(ad, ah);
        decimal? variacion = vendidoAnterior > 0 ? Math.Round((vendido - vendidoAnterior) / vendidoAnterior * 100, 1) : null;
        var nombreMes = elegido.ToString("MMMM 'de' yyyy", Es);
        var comparado = (enCurso ? "los mismos días de " : "") + anterior.ToString("MMMM", Es);
        var cobrado = Cobrado(rd, rh);
        var delMes = pedidos.Count(x => x.Fecha >= rd && x.Fecha < rh);
        var saldos = (await finanzas.Saldos()).GroupBy(x => x.PedidoId).Select(g => new { Saldo = g.Sum(x => x.Saldo), Vencimiento = g.Max(x => x.Vencimiento) })
            .Where(x => x.Saldo > 0).ToList();
        var porCobrar = saldos.Sum(x => x.Saldo);
        var vencido = saldos.Where(x => x.Vencimiento is { } v && HoraBolivia.Dia(v) < hoy).Sum(x => x.Saldo);
        string Lista<T>(IEnumerable<T> items, Func<T, string> texto) => items.Any() ? string.Join(", ", items.Select(texto)) : "ninguno";
        var texto = await plantillas.Mensaje("RESUMEN_MES", new Dictionary<string, string>
        {
            ["mes"] = nombreMes + (enCurso ? " (hasta hoy)" : ""),
            ["vendido"] = ServicioPlantillas.Dinero(vendido),
            ["pedidos"] = delMes.ToString(Es),
            ["comparacion"] = variacion is decimal v ? (v > 0 ? "+" : v < 0 ? "−" : "") + Math.Abs(v).ToString("0.#", Es) + " % frente a " + comparado
                : "en " + comparado + " no hubo ventas para comparar",
            ["cobrado"] = ServicioPlantillas.Dinero(cobrado),
            ["porCobrar"] = ServicioPlantillas.Dinero(porCobrar),
            ["masVendidos"] = Lista(MasVendidos(rd, rh, 3), x => $"{x.Producto} (Bs {ServicioPlantillas.Dinero(x.Importe)})"),
            ["mejoresClientes"] = Lista(MejoresClientes(rd, rh, 3), x => $"{x.Cliente} (Bs {ServicioPlantillas.Dinero(x.Importe)})"),
            ["sinMovimiento"] = Lista(quietos.Take(3), x => x.Producto) + (quietos.Count > 3 ? $" y {quietos.Count - 3} más" : "")
        });
        var resumen = new ResumenMes(elegido.ToString("yyyy-MM"), nombreMes, enCurso, vendido, delMes, cobrado, comparado, vendidoAnterior, variacion, texto);
        return new NegocioRespuesta(lista, resumen, porCobrar, vencido, dias, MasVendidos(inicioPeriodo, ahora, 10), MejoresClientes(inicioPeriodo, ahora, 10), quietos);
    }

    /// <summary>Productos a la venta con stock que no se venden hace 60 días o más (o nunca), con su stock en el almacén desde
    /// hace al menos dos semanas: lo recién llegado todavía no cuenta como quieto.</summary>
    private async Task<List<ProductoQuieto>> SinMovimiento(DateTime ahora, CancellationToken ct)
    {
        var stock = await (from e in db.Existencias.AsNoTracking()
                           join l in db.Lotes.AsNoTracking() on e.LoteId equals l.Id
                           join p in db.Productos.AsNoTracking() on l.ProductoId equals p.Id
                           where e.CantidadFisica > 0 && l.EliminadoEn == null && p.EliminadoEn == null && p.Activo
                                 && p.ClasificacionProducto.Familia != TipoProducto.INSUMO && l.Estado != EstadoLote.BLOQUEADO
                           select new { p.Id, p.Nombre, l.Unidad, e.CantidadFisica, l.FechaProduccion }).ToListAsync(ct);
        var ids = stock.Select(x => x.Id).Distinct().ToList();
        var ultimas = await (from c in db.Cargos.AsNoTracking()
                             join d in db.DetallesPedido.AsNoTracking() on c.DetallePedidoId equals d.Id
                             where !c.Anulado && c.EliminadoEn == null && ids.Contains(d.ProductoId)
                             group c by d.ProductoId into g
                             select new { ProductoId = g.Key, Ultima = g.Max(x => x.Fecha) }).ToDictionaryAsync(x => x.ProductoId, x => x.Ultima, ct);
        var limite = ahora.AddDays(-DiasSinMovimiento);
        return stock.GroupBy(x => x.Id)
            .Select(g => new ProductoQuieto(g.Key, g.First().Nombre, g.First().Unidad, g.Sum(x => x.CantidadFisica),
                ultimas.TryGetValue(g.Key, out var u) ? u : null, g.Min(x => x.FechaProduccion)))
            .Where(x => (x.UltimaVenta is null || x.UltimaVenta < limite) && x.EnStockDesde <= ahora.AddDays(-14))
            .OrderBy(x => x.UltimaVenta ?? DateTime.MinValue).ThenBy(x => x.EnStockDesde).ToList();
    }
}
