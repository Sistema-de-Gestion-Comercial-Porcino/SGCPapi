using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Respuestas;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Seguridad;

namespace SGCP.Api.Servicios;

public class ServicioTablero(SgcpContext db, ActorActual actor, ServicioFinanzas finanzas, IAlertasCamarasTablero camaras, TimeProvider reloj, ServicioStockBajo stockBajo)
{
    public async Task<TableroRespuesta> Consultar(DateOnly? desde, DateOnly? hasta, CancellationToken ct = default)
    {
        if (actor.Comprador) throw ReglaException.EnCampo("SIN_PERMISO", "Tu cuenta de comprador dispone de su resumen personal.", "", estado: 403);
        var ahora = reloj.GetUtcNow().UtcDateTime;
        var hoy = HoraBolivia.Dia(ahora);
        var fin = hasta ?? hoy;
        if (fin.Year < 2020 || fin.Year >= 9999)
            throw ReglaException.EnCampo("FILTRO_INVALIDO", "Selecciona un día Hasta válido, desde el año 2020.", "Hasta");
        var inicio = desde ?? fin.AddDays(-29);
        if (inicio.Year < 2020 || fin.Year >= 9999 || inicio > fin || fin.DayNumber - inicio.DayNumber > 365)
            throw ReglaException.EnCampo("FILTRO_INVALIDO", "Revisa el rango del tablero: Desde debe preceder a Hasta y el intervalo admite hasta 366 días, desde 2020.", "Hasta", fin.ToString("yyyy-MM-dd"));
        var (utcInicio, utcFin) = HoraBolivia.RangoUtc(inicio, fin);
        var (diaInicio, diaFin) = HoraBolivia.RangoUtc(hoy, hoy);
        var dinero = actor.Tiene("saldos.consultar");
        var pedidos = actor.Tiene("pedidos.consultar");
        var entregas = actor.Tiene("entregas.administrar");
        var inventario = actor.Tiene("inventario.consultar");

        CobradoTablero? cobrado = null;
        VendidoTablero? vendido = null;
        SaldoTablero? porCobrar = null;
        SenasTablero? senas = null;
        IReadOnlyList<ClienteSaldoTablero>? mayores = null;
        IReadOnlyList<EstadoTablero>? estados = null;
        IReadOnlyList<RepartidorTablero>? repartidores = null;
        InventarioTablero? stock = null;
        List<AlertaTablero>? alertas = inventario ? [] : null;
        int? pedidosHoy = null, sinPreparar = null, pendientes = null, observadas = null;
        var cobradoPorDia = new Dictionary<DateOnly, decimal>();
        var vendidoPorDia = new Dictionary<DateOnly, decimal>();
        bool camarasDisponibles = false;

        if (dinero)
        {
            var pagosHoy = await db.Pagos.AsNoTracking().Where(x => !x.Anulado && x.Fecha >= diaInicio && x.Fecha < diaFin).ToListAsync(ct);
            var devoluciones = await db.Senas.AsNoTracking().Where(x => x.ImporteDevuelto != null && x.FechaDevolucion != null &&
                ((x.FechaDevolucion >= utcInicio && x.FechaDevolucion < utcFin) || (x.FechaDevolucion >= diaInicio && x.FechaDevolucion < diaFin)))
                .Select(x => new { Fecha = x.FechaDevolucion!.Value, Importe = x.ImporteDevuelto!.Value, Medio = x.MedioDevolucion! }).ToListAsync(ct);
            var devueltasHoy = devoluciones.Where(x => x.Fecha >= diaInicio && x.Fecha < diaFin).ToArray();
            var entradas = pagosHoy.Sum(x => x.Importe);
            var salidas = devueltasHoy.Sum(x => x.Importe);
            cobrado = new(entradas - salidas, new[] { "Efectivo", "QR", "Transferencia", "Otro" }
                .Select(m => new ImporteMedio(m, pagosHoy.Where(x => Medio(x.Medio) == m).Sum(x => x.Importe)
                    - devueltasHoy.Where(x => Medio(x.Medio) == m).Sum(x => x.Importe))).ToArray(), entradas, salidas);
            var pagos = await db.Pagos.AsNoTracking().Where(x => !x.Anulado && x.Fecha >= utcInicio && x.Fecha < utcFin)
                .Select(x => new { x.Fecha, x.Importe }).ToListAsync(ct);
            cobradoPorDia = pagos.GroupBy(x => HoraBolivia.Dia(x.Fecha)).ToDictionary(g => g.Key, g => g.Sum(x => x.Importe));
            foreach (var d in devoluciones.Where(x => x.Fecha >= utcInicio && x.Fecha < utcFin))
            {
                var dia = HoraBolivia.Dia(d.Fecha);
                cobradoPorDia[dia] = cobradoPorDia.GetValueOrDefault(dia) - d.Importe;
            }
            var senasHoy = await (from s in db.Senas.AsNoTracking() join p in db.Pagos.AsNoTracking() on s.PagoId equals p.Id
                where !p.Anulado && p.Fecha >= diaInicio && p.Fecha < diaFin
                select new { p.Importe, s.ResueltaEn, Aplicada = db.AplicacionesPago.Any(a => a.SenaId == s.Id) }).ToListAsync(ct);
            senas = new(senasHoy.Sum(x => x.Importe), senasHoy.Count, senasHoy.Count(x => x.ResueltaEn is null && !x.Aplicada));
            // Un ajuste negativo reduce el saldo del pedido: no descartarlo antes de sumar.
            var saldos = (await finanzas.Saldos()).GroupBy(x => x.PedidoId)
                .Select(g => g.First() with { Saldo = g.Sum(x => x.Saldo) }).Where(x => x.Saldo > 0).ToArray();
            bool Vencido(SaldoCargo s) => s.Vencimiento is { } fecha && HoraBolivia.Dia(fecha) < hoy;
            var idsClientes = saldos.Select(s => s.ClienteId).Distinct().ToArray();
            var clientes = await db.Clientes.AsNoTracking().Where(x => idsClientes.Contains(x.Id))
                .Select(x => new { x.Id, x.Nombre }).ToDictionaryAsync(x => x.Id, x => x.Nombre, ct);
            porCobrar = new(saldos.Sum(x => x.Saldo), saldos.Where(Vencido).Sum(x => x.Saldo),
                saldos.Select(x => x.ClienteId).Distinct().Count(), saldos.Where(Vencido).Select(x => x.ClienteId).Distinct().Count());
            mayores = saldos.GroupBy(x => x.ClienteId).Select(g => new ClienteSaldoTablero(clientes.GetValueOrDefault(g.Key, "Cliente"),
                g.Sum(x => x.Saldo), g.Where(Vencido).Select(x => hoy.DayNumber - HoraBolivia.Dia(x.Vencimiento!.Value).DayNumber).DefaultIfEmpty(0).Max()))
                .OrderByDescending(x => x.Saldo).ThenBy(x => x.Nombre).Take(5).ToArray();
        }

        if (pedidos)
        {
            var cargos = await (from c in db.Cargos.AsNoTracking() join p in db.Pedidos.AsNoTracking() on c.PedidoId equals p.Id
                where !c.Anulado && p.EstadoComercial != EstadoComercial.CANCELADO &&
                    ((c.Fecha >= utcInicio && c.Fecha < utcFin) || (c.Fecha >= diaInicio && c.Fecha < diaFin))
                select new { c.PedidoId, c.Fecha, c.Importe }).ToListAsync(ct);
            var ids = cargos.Select(x => x.PedidoId).Distinct().ToArray();
            var modalidades = await db.Entregas.AsNoTracking().Where(x => ids.Contains(x.PedidoId) && x.Estado != EstadoEntrega.CANCELADA)
                .Select(x => new { x.PedidoId, x.Modalidad }).ToDictionaryAsync(x => x.PedidoId, x => x.Modalidad, ct);
            var deHoy = cargos.Where(x => x.Fecha >= diaInicio && x.Fecha < diaFin).ToArray();
            vendido = new(deHoy.Sum(x => x.Importe),
                deHoy.Where(x => modalidades.GetValueOrDefault(x.PedidoId) == ModalidadEntrega.RETIRO_LOCAL && modalidades.ContainsKey(x.PedidoId)).Sum(x => x.Importe),
                deHoy.Where(x => modalidades.GetValueOrDefault(x.PedidoId) == ModalidadEntrega.DOMICILIO && modalidades.ContainsKey(x.PedidoId)).Sum(x => x.Importe),
                deHoy.Where(x => !modalidades.ContainsKey(x.PedidoId)).Sum(x => x.Importe), deHoy.Select(x => x.PedidoId).Distinct().Count());
            vendidoPorDia = cargos.Where(x => x.Fecha >= utcInicio && x.Fecha < utcFin).GroupBy(x => HoraBolivia.Dia(x.Fecha)).ToDictionary(g => g.Key, g => g.Sum(x => x.Importe));
            var hoyPedidos = await db.Pedidos.AsNoTracking().Where(x => x.EstadoComercial != EstadoComercial.CANCELADO && x.FechaComprometida >= diaInicio && x.FechaComprometida < diaFin)
                .Select(x => new { x.EstadoPreparacion }).ToListAsync(ct);
            pedidosHoy = hoyPedidos.Count;
            sinPreparar = hoyPedidos.Count(x => x.EstadoPreparacion != EstadoPreparacion.PREPARADO);
            var listaPedidos = await db.Pedidos.AsNoTracking().Where(x => x.Fecha >= utcInicio && x.Fecha < utcFin)
                .Select(x => new { x.Id, x.EstadoComercial, x.EstadoPreparacion }).ToListAsync(ct);
            var pedidosIds = listaPedidos.Select(x => x.Id).ToArray();
            var estadoEntrega = await db.Entregas.AsNoTracking().Where(x => pedidosIds.Contains(x.PedidoId))
                .Select(x => new { x.PedidoId, x.Estado }).ToDictionaryAsync(x => x.PedidoId, x => (EstadoEntrega?)x.Estado, ct);
            var conteos = listaPedidos.Select(x => EstadoPedido(x.EstadoComercial, x.EstadoPreparacion, estadoEntrega.GetValueOrDefault(x.Id))).GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
            estados = new[] { "CONFIRMADO", "EN_PREPARACION", "DESPACHADO", "ENTREGADO", "CANCELADO" }.Select(x => new EstadoTablero(x, conteos.GetValueOrDefault(x))).ToArray();
        }

        if (entregas)
        {
            var lista = await db.Entregas.AsNoTracking().Where(x => x.Estado != EstadoEntrega.CANCELADA && x.FechaPrevista >= diaInicio && x.FechaPrevista < diaFin)
                .Select(x => new { x.ResponsableId, x.Estado }).ToListAsync(ct);
            pendientes = await db.Entregas.CountAsync(x => x.Estado == EstadoEntrega.PREPARADA || x.Estado == EstadoEntrega.DESPACHADA, ct);
            observadas = await db.Entregas.CountAsync(x => x.Estado == EstadoEntrega.OBSERVADA, ct);
            var ids = lista.Select(x => x.ResponsableId).Distinct().ToArray();
            var nombres = await db.Usuarios.AsNoTracking().Where(x => ids.Contains(x.Id)).Select(x => new { x.Id, x.Nombre }).ToDictionaryAsync(x => x.Id, x => x.Nombre, ct);
            repartidores = lista.GroupBy(x => x.ResponsableId).Select(g => new RepartidorTablero(nombres.GetValueOrDefault(g.Key, "Responsable de entrega"),
                g.Count(x => x.Estado == EstadoEntrega.ENTREGADA), g.Count(x => x.Estado is EstadoEntrega.PREPARADA or EstadoEntrega.DESPACHADA), g.Count(x => x.Estado == EstadoEntrega.OBSERVADA)))
                .OrderBy(x => x.Nombre).ToArray();
        }

        if (inventario)
        {
            var existencias = await (from e in db.Existencias.AsNoTracking() join l in db.Lotes.AsNoTracking() on e.LoteId equals l.Id
                join p in db.Productos.AsNoTracking() on l.ProductoId equals p.Id
                where e.CantidadFisica > 0 select new { e.Id, e.LoteId, e.CantidadFisica, l.Codigo, l.Unidad, l.Estado, l.Vencimiento, Producto = p.Nombre }).ToListAsync(ct);
            var ids = existencias.Select(x => x.Id).ToArray();
            var reservas = await db.Reservas.AsNoTracking().Where(x => ids.Contains(x.ExistenciaId) && x.Estado == EstadoReserva.ACTIVA)
                .Select(x => new { x.ExistenciaId, x.Cantidad }).ToListAsync(ct);
            var porExistencia = reservas.GroupBy(x => x.ExistenciaId).ToDictionary(g => g.Key, g => g.Sum(x => x.Cantidad));
            decimal Disponible(decimal fisico, Guid id) => Math.Max(0, fisico - porExistencia.GetValueOrDefault(id));
            var aptas = existencias.Where(x => x.Estado == EstadoLote.APTO && x.Vencimiento > ahora).ToArray();
            stock = new(aptas.Where(x => x.Unidad is "kg" or "g").Sum(x => Disponible(x.CantidadFisica, x.Id) / (x.Unidad == "g" ? 1000m : 1m)),
                aptas.Where(x => x.Unidad == "unidad").Sum(x => Disponible(x.CantidadFisica, x.Id)),
                existencias.Select(x => x.LoteId).Distinct().Count(), await db.Lotes.CountAsync(x => x.Estado == EstadoLote.BLOQUEADO, ct));
            foreach (var grupo in existencias.GroupBy(x => x.LoteId))
            {
                var l = grupo.First();
                var dias = HoraBolivia.Dia(l.Vencimiento).DayNumber - hoy.DayNumber;
                if (l.Vencimiento <= ahora || dias <= 3)
                    alertas!.Add(new(l.Vencimiento <= ahora ? "LOTE_VENCIDO" : "LOTE_POR_VENCER", l.Vencimiento <= ahora ? "alta" : "media",
                        l.Vencimiento <= ahora ? $"Lote {l.Codigo} vencido con stock" : $"Lote {l.Codigo} por vencer",
                        $"{l.Producto} · vence {HoraBolivia.Dia(l.Vencimiento):dd/MM/yyyy} · {grupo.Sum(x => x.CantidadFisica):0.###} {l.Unidad}", $"/Almacen/Lote/{l.LoteId}"));
            }
            // Stock bajo: un aviso por producto hasta cinco; con más, uno que los resume y lleva a la lista.
            var bajos = await stockBajo.Consultar(ct);
            foreach (var b in bajos.Take(bajos.Count > 5 ? 4 : 5))
                alertas!.Add(new("STOCK_BAJO", b.Agotado ? "alta" : "media", b.Agotado ? $"{b.Nombre} agotado" : $"{b.Nombre} bajo el mínimo",
                    $"Disponible {b.Disponible:0.###} {b.Unidad} · mínimo {b.Minimo:0.###} {b.Unidad}" + (b.EnProduccion > 0 ? $" · en producción {b.EnProduccion:0.###}" : ""), "/Almacen/StockBajo"));
            if (bajos.Count > 5)
                alertas!.Add(new("STOCK_BAJO", bajos.Skip(4).Any(x => x.Agotado) ? "alta" : "media", $"{bajos.Count - 4} productos más bajo el mínimo",
                    string.Join(", ", bajos.Skip(4).Take(3).Select(x => x.Nombre)) + (bajos.Count > 7 ? "…" : ""), "/Almacen/StockBajo"));
            var lectura = await camaras.Consultar(ct);
            camarasDisponibles = lectura.Disponible;
            alertas!.AddRange(lectura.Alertas);
        }

        return new TableroRespuesta
        {
            Hoy = hoy, Desde = inicio, Hasta = fin, Cobrado = cobrado, Vendido = vendido, PorCobrar = porCobrar, Senas = senas,
            Operacion = new(pedidosHoy, sinPreparar, pendientes, observadas), Inventario = stock,
            Serie = dinero || pedidos ? Enumerable.Range(0, fin.DayNumber - inicio.DayNumber + 1).Select(i => inicio.AddDays(i))
                .Select(d => new PuntoTablero(d, dinero ? cobradoPorDia.GetValueOrDefault(d) : null, pedidos ? vendidoPorDia.GetValueOrDefault(d) : null)).ToArray() : null,
            PedidosPorEstado = estados, ClientesConSaldo = mayores, EntregasPorRepartidor = repartidores,
            Alertas = alertas?.OrderBy(x => x.Gravedad == "alta" ? 0 : 1).ThenBy(x => x.Titulo).ToArray(), CamarasDisponibles = camarasDisponibles
        };
    }

    public static string Medio(string medio) => medio.Trim().ToUpperInvariant() switch { "EFECTIVO" => "Efectivo", "QR" => "QR", "TRANSFERENCIA" or "TRANSFERENCIA BANCARIA" => "Transferencia", _ => "Otro" };
    public static string EstadoPedido(EstadoComercial comercial, EstadoPreparacion preparacion, EstadoEntrega? entrega) =>
        comercial == EstadoComercial.CANCELADO ? "CANCELADO" : entrega == EstadoEntrega.ENTREGADA ? "ENTREGADO" : entrega == EstadoEntrega.DESPACHADA ? "DESPACHADO" :
        preparacion is EstadoPreparacion.PROGRAMADA or EstadoPreparacion.EN_PREPARACION or EstadoPreparacion.PREPARADO ? "EN_PREPARACION" : "CONFIRMADO";
}
