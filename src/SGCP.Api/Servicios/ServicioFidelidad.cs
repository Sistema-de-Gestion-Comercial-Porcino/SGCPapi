using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Entidades;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Seguridad;

namespace SGCP.Api.Servicios;

public record ClienteFiel(Guid ClienteId, string Cliente, string Telefono, DateTime ClienteDesde, int MesesAntiguedad, int Pedidos,
    decimal TotalComprado, bool Elegible, string Motivo);

/// <summary>Sprint 6 · Descuento por fidelidad (observación de la defensa: marketing de ventas, «descuento a los clientes más
/// antiguos»). Al confirmar el pedido de un cliente fiel se agrega un cargo de ajuste negativo por el porcentaje configurado
/// sobre sus productos; el descuento se recalcula solo cuando cambia lo que se cobra (peso real, ajuste del pedido).</summary>
public class ServicioFidelidad(SgcpContext db, UnidadTrabajo unidad, ActorActual actor, ServicioAuditoria auditoria)
{
    public const string Marca = "FIDELIDAD";

    public async Task<ConfiguracionFidelidad> Configuracion() =>
        await db.ConfiguracionesFidelidad.FindAsync(ConfiguracionFidelidad.Unica) ?? new ConfiguracionFidelidad();

    public Task<ConfiguracionFidelidad> Configurar(FidelidadPeticion p) => unidad.Ejecutar(async () =>
    {
        if (p.MesesAntiguedad is < 0 or > 120)
            throw ReglaException.EnCampo("FIDELIDAD_INVALIDA", "La antigüedad va de 0 a 120 meses.", "MesesAntiguedad", p.MesesAntiguedad);
        if (p.PedidosMinimos is < 0 or > 1000)
            throw ReglaException.EnCampo("FIDELIDAD_INVALIDA", "Los pedidos anteriores van de 0 a 1000.", "PedidosMinimos", p.PedidosMinimos);
        if (p.Porcentaje <= 0 || p.Porcentaje > 30 || decimal.Round(p.Porcentaje, 2) != p.Porcentaje)
            throw ReglaException.EnCampo("FIDELIDAD_INVALIDA", "El descuento va de 0,01 % a 30 %, con hasta dos decimales.", "Porcentaje", p.Porcentaje);
        var c = await db.ConfiguracionesFidelidad.FindAsync(ConfiguracionFidelidad.Unica);
        if (c is null)
            db.ConfiguracionesFidelidad.Add(c = new ConfiguracionFidelidad());
        c.Activa = p.Activa;
        c.MesesAntiguedad = p.MesesAntiguedad;
        c.PedidosMinimos = p.PedidosMinimos;
        c.Porcentaje = p.Porcentaje;
        c.ActualizadaEn = DateTime.UtcNow;
        c.ActualizadaPorId = actor.Id;
        auditoria.Registrar($"CONFIGURAR_FIDELIDAD {(p.Activa ? "activa" : "inactiva")} {p.MesesAntiguedad} meses, {p.PedidosMinimos} pedidos, {p.Porcentaje:0.##} %",
            "ConfiguracionFidelidad", Guid.Empty);
        return c;
    });

    /// <summary>Clientes activos con su antigüedad, pedidos y total comprado; los fieles primero.</summary>
    public async Task<List<ClienteFiel>> Clientes(Guid? clienteId = null)
    {
        var config = await Configuracion();
        var clientes = await db.Clientes.AsNoTracking().Vigentes().Where(x => x.Activo && (clienteId == null || x.Id == clienteId))
            .Select(x => new { x.Id, x.Nombre, x.Telefono, x.FechaAlta }).ToListAsync();
        var ids = clientes.Select(x => x.Id).ToList();
        var pedidos = await db.Pedidos.AsNoTracking().Vigentes()
            .Where(x => ids.Contains(x.ClienteId) && x.EstadoComercial != EstadoComercial.CANCELADO)
            .Select(x => new { x.Id, x.ClienteId, x.Fecha }).ToListAsync();
        var pedidoIds = pedidos.Select(x => x.Id).ToList();
        var cargos = await db.Cargos.AsNoTracking().Vigentes()
            .Where(x => pedidoIds.Contains(x.PedidoId) && !x.Anulado && (x.Tipo == TipoCargo.PRODUCTO || x.AcuerdoServicio == Marca))
            .Select(x => new { x.PedidoId, x.Importe }).ToListAsync();
        var clientePorPedido = pedidos.ToDictionary(x => x.Id, x => x.ClienteId);
        return clientes.Select(c =>
        {
            var suyos = pedidos.Where(x => x.ClienteId == c.Id).ToList();
            var desde = suyos.Count > 0 && suyos.Min(x => x.Fecha) < c.FechaAlta ? suyos.Min(x => x.Fecha) : c.FechaAlta;
            var meses = Meses(desde, DateTime.UtcNow);
            var total = cargos.Where(x => clientePorPedido[x.PedidoId] == c.Id).Sum(x => x.Importe);
            var (elegible, motivo) = Evaluar(config, meses, suyos.Count);
            return new ClienteFiel(c.Id, c.Nombre, c.Telefono, desde, meses, suyos.Count, Consultas.Dinero(total), elegible, motivo);
        }).OrderByDescending(x => x.Elegible).ThenByDescending(x => x.MesesAntiguedad).ThenByDescending(x => x.Pedidos).ThenBy(x => x.Cliente).ToList();
    }

    /// <summary>Al confirmar: si el cliente es fiel (sin contar este pedido), fija el porcentaje y crea el cargo de descuento.</summary>
    public async Task<decimal> Aplicar(Pedido pedido)
    {
        var config = await Configuracion();
        if (!config.Activa)
            return 0;
        var cliente = await db.Clientes.FindAsync(pedido.ClienteId);
        if (cliente is null)
            return 0;
        var anteriores = await db.Pedidos.Vigentes()
            .Where(x => x.ClienteId == pedido.ClienteId && x.Id != pedido.Id && x.EstadoComercial != EstadoComercial.CANCELADO)
            .Select(x => x.Fecha).ToListAsync();
        var desde = anteriores.Count > 0 && anteriores.Min() < cliente.FechaAlta ? anteriores.Min() : cliente.FechaAlta;
        if (!Evaluar(config, Meses(desde, DateTime.UtcNow), anteriores.Count).Elegible)
            return 0;
        pedido.DescuentoFidelidad = config.Porcentaje;
        await Recalcular(pedido.Id);
        auditoria.Registrar($"DESCUENTO_FIDELIDAD {config.Porcentaje:0.##} %", "Pedido", pedido.Id);
        return config.Porcentaje;
    }

    /// <summary>Deja el cargo de descuento en el porcentaje del pedido sobre sus productos vigentes. Sin productos, lo anula.</summary>
    public async Task Recalcular(Guid pedidoId)
    {
        var pedido = await db.Pedidos.FindAsync(pedidoId);
        if (pedido is null || pedido.DescuentoFidelidad <= 0)
            return;
        await db.SaveChangesAsync();
        // Se filtran en memoria: un cargo anulado o cambiado en esta operación todavía no está guardado.
        var cargos = await db.Cargos.Where(x => x.PedidoId == pedidoId && (x.Tipo == TipoCargo.PRODUCTO || x.Tipo == TipoCargo.AJUSTE)).ToListAsync();
        var productos = cargos.Where(x => x.Tipo == TipoCargo.PRODUCTO && !x.Anulado && x.EliminadoEn == null).Sum(x => x.Importe);
        var descuento = Consultas.Dinero(productos * pedido.DescuentoFidelidad / 100);
        var cargo = cargos.SingleOrDefault(x => x.Tipo == TipoCargo.AJUSTE && x.AcuerdoServicio == Marca && !x.Anulado && x.EliminadoEn == null);
        if (descuento <= 0)
        {
            if (cargo is not null)
            {
                cargo.Anulado = true;
                cargo.MotivoAnulacion = "El pedido ya no tiene productos que descontar.";
            }
            return;
        }
        if (cargo is null)
        {
            var codigo = await db.Pedidos.Where(x => x.Id == pedidoId).Select(x => x.Codigo).SingleAsync();
            db.Cargos.Add(new Cargo
            {
                PedidoId = pedidoId,
                Tipo = TipoCargo.AJUSTE,
                Concepto = $"Descuento por fidelidad ({pedido.DescuentoFidelidad:0.##} %) · pedido {codigo}",
                AcuerdoServicio = Marca,
                Importe = -descuento,
                Fecha = DateTime.UtcNow,
                PrestadoEn = DateTime.UtcNow
            });
        }
        else
            cargo.Importe = -descuento;
    }

    private static (bool Elegible, string Motivo) Evaluar(ConfiguracionFidelidad c, int meses, int pedidos)
    {
        if (!c.Activa)
            return (false, "El descuento por fidelidad está desactivado.");
        if (meses < c.MesesAntiguedad)
            return (false, $"Le faltan {c.MesesAntiguedad - meses} meses de antigüedad.");
        if (pedidos < c.PedidosMinimos)
            return (false, $"Le faltan {c.PedidosMinimos - pedidos} pedidos.");
        return (true, $"Cliente fiel: {c.Porcentaje:0.##} % de descuento en su próximo pedido.");
    }

    public static int Meses(DateTime desde, DateTime hasta)
    {
        var meses = (hasta.Year - desde.Year) * 12 + hasta.Month - desde.Month;
        return Math.Max(0, hasta.Day < desde.Day ? meses - 1 : meses);
    }
}
