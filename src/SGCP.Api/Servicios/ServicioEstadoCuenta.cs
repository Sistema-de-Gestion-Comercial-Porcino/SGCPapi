using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Enumeraciones;

namespace SGCP.Api.Servicios;

public record MovimientoEstadoCuenta(DateTime Fecha, string Documento, string Concepto, decimal Debe, decimal Haber, decimal Saldo);

/// <summary>Pedido con saldo pendiente: su vencimiento y los días de atraso, con la regla del tablero.</summary>
public record PedidoEstadoCuenta(Guid PedidoId, string Pedido, string? NotaVenta, decimal Saldo, DateTime? Vencimiento, bool Vencido, int DiasAtraso);

public record EstadoCuenta(
    Guid ClienteId,
    string Cliente,
    string DocumentoCliente,
    DateOnly Desde,
    DateOnly Hasta,
    decimal SaldoAnterior,
    IReadOnlyList<MovimientoEstadoCuenta> Movimientos,
    decimal TotalDebe,
    decimal TotalHaber,
    decimal Saldo,
    string SaldoEnLetras,
    IReadOnlyList<PedidoEstadoCuenta> Pedidos);

public class ServicioEstadoCuenta(SgcpContext db, ServicioFinanzas finanzas)
{
    public const string SaldoAnterior = "Saldo anterior";

    public async Task<EstadoCuenta> Consultar(Guid clienteId, DateOnly desde, DateOnly hasta)
    {
        var cliente = await db.Clientes.AsNoTracking().SingleAsync(x => x.Id == clienteId);
        var notas = await db.NotasVenta.AsNoTracking().Where(x => x.ClienteId == clienteId && !x.Anulada)
            .Select(x => new { x.PedidoId, x.Codigo, x.Numero }).ToListAsync();
        var notaPorPedido = notas.GroupBy(x => x.PedidoId).ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Numero).First().Codigo);
        string Documento(Guid pedidoId, string codigo) => notaPorPedido.TryGetValue(pedidoId, out var nv) ? $"{codigo} · {nv}" : codigo;

        // Debe: cargos no anulados ni en la papelera (el ajuste resta, porque su importe es negativo).
        var cargos = await (from c in db.Cargos.AsNoTracking()
                            join p in db.Pedidos.AsNoTracking() on c.PedidoId equals p.Id
                            where p.ClienteId == clienteId && !c.Anulado && c.EliminadoEn == null
                            select new { c.Fecha, c.PedidoId, p.Codigo, c.Concepto, c.Importe }).ToListAsync();

        // Haber: pagos y señas no anulados ni en la papelera.
        var pagos = await (from p in db.Pagos.AsNoTracking()
                           join s in db.Senas.AsNoTracking() on p.Id equals s.PagoId into senas
                           from s in senas.DefaultIfEmpty()
                           join pe in db.Pedidos.AsNoTracking() on s.PedidoId equals pe.Id into pedidos
                           from pe in pedidos.DefaultIfEmpty()
                           where p.ClienteId == clienteId && !p.Anulado && p.EliminadoEn == null && (s == null || s.EliminadoEn == null)
                           select new
                           {
                               p.Fecha, p.ReferenciaUnica, p.Medio, p.Importe, p.Tipo,
                               Pedido = pe == null ? null : pe.Codigo,
                               s.ImporteDevuelto, s.FechaDevolucion, s.MedioDevolucion, s.ReferenciaDevolucion
                           }).ToListAsync();

        // Orden con la misma fecha: cargo, luego abono y al final la devolución de una seña
        // (una devolución nunca puede aparecer antes de la seña que devuelve).
        var todos = new List<(MovimientoEstadoCuenta Mov, int Orden)>();
        todos.AddRange(cargos.Select(x => (new MovimientoEstadoCuenta(x.Fecha, Documento(x.PedidoId, x.Codigo), x.Concepto, x.Importe, 0m, 0m), 0)));
        foreach (var p in pagos)
        {
            var sena = p.Tipo == TipoPago.SENA;
            todos.Add((new(p.Fecha, p.ReferenciaUnica,
                sena ? "Seña" + (p.Pedido is null ? "" : " del pedido " + p.Pedido) + " · " + p.Medio : "Pago · " + p.Medio,
                0m, p.Importe, 0m), 1));
            // Devolución de una seña: vuelve al debe en la fecha en que se devolvió.
            if (sena && p.ImporteDevuelto is { } devuelto && devuelto > 0 && p.FechaDevolucion is { } fecha)
                todos.Add((new(fecha, string.IsNullOrWhiteSpace(p.ReferenciaDevolucion) ? p.ReferenciaUnica : p.ReferenciaDevolucion!,
                    $"Devolución de la seña {p.ReferenciaUnica}" + (string.IsNullOrWhiteSpace(p.MedioDevolucion) ? "" : " · " + p.MedioDevolucion),
                    devuelto, 0m, 0m), 2));
        }

        var ordenados = todos.OrderBy(x => x.Mov.Fecha).ThenBy(x => x.Orden).ThenBy(x => x.Mov.Documento).Select(x => x.Mov).ToList();
        var anteriores = ordenados.Where(x => HoraBolivia.Dia(x.Fecha) < desde).ToList();
        var saldoAnterior = anteriores.Sum(x => x.Debe - x.Haber);
        var saldo = saldoAnterior;
        var movimientos = new List<MovimientoEstadoCuenta>();
        if (anteriores.Count > 0)
            movimientos.Add(new(HoraBolivia.InicioUtc(desde), "—", SaldoAnterior, 0m, 0m, saldoAnterior));
        foreach (var m in ordenados.Where(x => HoraBolivia.Dia(x.Fecha) >= desde && HoraBolivia.Dia(x.Fecha) <= hasta))
        {
            saldo += m.Debe - m.Haber;
            movimientos.Add(m with { Saldo = saldo });
        }

        // Pedidos con saldo: vencimiento de la condición de pago y días de atraso (misma regla del tablero).
        var hoy = HoraBolivia.Dia(DateTime.UtcNow);
        var codigos = cargos.GroupBy(x => x.PedidoId).ToDictionary(g => g.Key, g => g.First().Codigo);
        var pedidosConSaldo = (await finanzas.Saldos(clienteId)).GroupBy(x => x.PedidoId)
            .Select(g => new { PedidoId = g.Key, Saldo = g.Sum(x => x.Saldo), g.First().Vencimiento })
            .Where(x => x.Saldo > 0)
            .Select(x =>
            {
                var vencido = x.Vencimiento is { } v && HoraBolivia.Dia(v) < hoy;
                var codigo = codigos.GetValueOrDefault(x.PedidoId, "");
                return new PedidoEstadoCuenta(x.PedidoId, codigo, notaPorPedido.GetValueOrDefault(x.PedidoId), x.Saldo, x.Vencimiento,
                    vencido, vencido ? hoy.DayNumber - HoraBolivia.Dia(x.Vencimiento!.Value).DayNumber : 0);
            })
            .OrderByDescending(x => x.DiasAtraso).ThenBy(x => x.Pedido).ToList();

        // La línea «Saldo anterior» no tiene debe ni haber: los totales son solo del periodo.
        return new EstadoCuenta(cliente.Id, cliente.Nombre, cliente.IdentificacionFiscal, desde, hasta, saldoAnterior, movimientos,
            movimientos.Sum(x => x.Debe), movimientos.Sum(x => x.Haber), saldo,
            ImporteEnLetras.Bolivianos(Math.Abs(saldo)) + (saldo < 0 ? " A FAVOR DEL CLIENTE" : ""), pedidosConSaldo);
    }
}
