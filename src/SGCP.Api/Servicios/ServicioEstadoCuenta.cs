using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Datos;

namespace SGCP.Api.Servicios;

public record MovimientoEstadoCuenta(DateTime Fecha, string Documento, string Concepto, decimal Debe, decimal Haber, decimal Saldo);

public class ServicioEstadoCuenta(SgcpContext db)
{
    public async Task<IReadOnlyList<MovimientoEstadoCuenta>> Movimientos(Guid clienteId, DateOnly desde, DateOnly hasta)
    {
        var cargos = await db.Cargos.AsNoTracking()
            .Where(x => x.PedidoId != Guid.Empty && !x.Anulado && x.EliminadoEn == null)
            .Join(db.Pedidos.AsNoTracking().Where(x => x.ClienteId == clienteId),
                cargo => cargo.PedidoId, pedido => pedido.Id, (cargo, pedido) => new { cargo, pedido })
            .Select(x => new MovimientoEstadoCuenta(x.cargo.Fecha, x.pedido.Codigo, x.cargo.Concepto, x.cargo.Importe, 0m, 0m)).ToListAsync();

        var pagos = await db.Pagos.AsNoTracking()
            .Where(x => x.ClienteId == clienteId && !x.Anulado && x.EliminadoEn == null)
            .Select(x => new MovimientoEstadoCuenta(x.Fecha, x.ReferenciaUnica, "Pago recibido", 0m, x.Importe, 0m)).ToListAsync();

        var movimientos = cargos.Concat(pagos).Where(x => HoraBolivia.Dia(x.Fecha) >= desde && HoraBolivia.Dia(x.Fecha) <= hasta)
            .OrderBy(x => x.Fecha).ThenBy(x => x.Documento).ToList();
        decimal saldo = 0m;
        var resultado = new List<MovimientoEstadoCuenta>();
        foreach (var m in movimientos)
        {
            saldo += m.Debe - m.Haber;
            resultado.Add(m with { Saldo = saldo });
        }
        return resultado;
    }
}
