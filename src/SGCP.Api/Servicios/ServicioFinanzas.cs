using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Contratos.Respuestas;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Entidades;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Patrones.Comercial;
using SGCP.Api.Seguridad;

namespace SGCP.Api.Servicios;

public record RecordatorioCobro(Guid CondicionPagoId, Guid PedidoId, string Pedido, Guid ClienteId, string Cliente, string Telefono,
    DateTime Vencimiento, decimal Saldo, string Estado, int DiasVencido, string Mensaje, string? EnlaceWhatsApp);
/// <summary>Saldo de un cargo. <paramref name="Descontado"/> (Sprint 6): parte cubierta por los descuentos del pedido (fidelización,
/// oferta o cupón), que se restan de lo que falta pagar de sus productos en lugar de quedar como un cargo negativo aparte. En el
/// cargo del descuento, lo que ya se usó (negativo).</summary>
public record SaldoCargo(Guid CargoId, Guid PedidoId, Guid ClienteId, TipoCargo Tipo, string Concepto,
    decimal Importe, decimal Aplicado, decimal Saldo, string Condicion, DateTime? Vencimiento, DateTime Fecha, decimal Descontado = 0);
/// <summary>Pago registrado: su número (REC-…), lo aplicado a cada cargo y si ya estaba registrado (el mismo envío llegó dos veces).</summary>
public record SenaRegistrada(Guid Id, Guid PagoId, string Referencia, bool Repetido = false);
public record PagoRegistrado(Guid Id, string Referencia, decimal Importe, List<AplicacionPeticion> Aplicaciones, bool Repetido = false);

public class ServicioFinanzas(SgcpContext db, UnidadTrabajo unidad, ActorActual actor,
    ServicioAuditoria auditoria, SelectorCondicion estrategias, ServicioEliminacion eliminacion, ServicioNotasVenta notas,
    GeneradorCodigo codigos, ServicioPlantillas plantillas)
{
    private static readonly System.Globalization.CultureInfo Bolivia = System.Globalization.CultureInfo.GetCultureInfo("es-BO");
    public async Task<List<SaldoCargo>> Saldos(Guid? clienteId = null, Guid? pedidoId = null)
    {
        if (actor.Comprador)
        {
            if (clienteId is not null)
                actor.VerCliente(clienteId.Value);
            clienteId = actor.ClienteId ?? throw new ReglaException("SIN_CLIENTE", "Cuenta sin cliente asociado.", 403).ConDetalle("ClienteId", null, "Operación de cobranza seleccionada");
        }
        var filas = await (from c in db.Cargos.AsNoTracking()
                           join p in db.Pedidos on c.PedidoId equals p.Id
                           where !c.Anulado && (clienteId == null || p.ClienteId == clienteId) && (pedidoId == null || p.Id == pedidoId)
                           select new
                           {
                               Cargo = c,
                               p.ClienteId,
                               // Sprint 6: el porcentaje de oferta de la línea, para restar el descuento del producto que lo tuvo.
                               Oferta = db.DetallesPedido.Where(d => d.Id == c.DetallePedidoId).Select(d => (decimal?)d.DescuentoOferta).FirstOrDefault() ?? 0
                           }).ToListAsync();
        // Rendimiento: las aplicaciones y condiciones se filtran con el mismo cliente o pedido en la base (antes se mandaba la
        // lista de todos los cargos en un IN y se recorría por cargo), y se agrupan una sola vez.
        var aplicaciones = (await (from a in db.AplicacionesPago.AsNoTracking()
                                   join pg in db.Pagos on a.PagoId equals pg.Id
                                   join c in db.Cargos on a.CargoId equals c.Id
                                   join pe in db.Pedidos on c.PedidoId equals pe.Id
                                   where !pg.Anulado && !c.Anulado && (clienteId == null || pe.ClienteId == clienteId) && (pedidoId == null || pe.Id == pedidoId)
                                   select new { a.CargoId, a.Importe }).ToListAsync())
            .GroupBy(x => x.CargoId).ToDictionary(g => g.Key, g => g.Sum(x => x.Importe));
        var condiciones = await (from x in db.CondicionesPago.AsNoTracking()
                                 join pe in db.Pedidos on x.PedidoId equals pe.Id
                                 where x.Activa && (clienteId == null || pe.ClienteId == clienteId) && (pedidoId == null || pe.Id == pedidoId)
                                 select x).ToDictionaryAsync(x => x.PedidoId);
        var saldos = filas.Select(x =>
        {
            var aplicado = aplicaciones.GetValueOrDefault(x.Cargo.Id);
            condiciones.TryGetValue(x.Cargo.PedidoId, out var condicion);
            var estado = condicion is null ? "SIN_ACUERDO" : condicion.Modalidad != FormaPago.CREDITO_ACORDADO ? "CONTADO" :
                condicion.Vencimiento <= DateTime.UtcNow ? "CREDITO_VENCIDO" : "CREDITO_VIGENTE";
            return new SaldoCargo(x.Cargo.Id, x.Cargo.PedidoId, x.ClienteId, x.Cargo.Tipo,
                x.Cargo.Concepto, x.Cargo.Importe, aplicado, x.Cargo.Importe - aplicado, estado, condicion?.Vencimiento, x.Cargo.Fecha);
        }).ToList();
        return NetearDescuentos(saldos, filas.Where(x => x.Oferta > 0).ToDictionary(x => x.Cargo.Id, x => x.Oferta));
    }

    /// <summary>
    /// Sprint 6 · Los descuentos del pedido (cargos negativos) se restan de lo que falta pagar de sus cargos, en el orden en que
    /// se crearon. Antes quedaban aparte: un pedido de Bs 120 con descuento de Bs 12,60, pagado con Bs 107,40, mostraba «por
    /// productos Bs 12,60» y «descuentos −Bs 12,60». El total no cambia; si el descuento supera lo que falta, el resto queda a
    /// favor del cliente en el cargo del descuento.
    /// </summary>
    public static List<SaldoCargo> NetearDescuentos(List<SaldoCargo> saldos, IReadOnlyDictionary<Guid, decimal>? ofertas = null)
    {
        var resultado = saldos.ToDictionary(x => x.CargoId);
        void Usar(Guid cargo, Guid descuento, decimal importe)
        {
            var c = resultado[cargo];
            resultado[cargo] = c with { Saldo = c.Saldo - importe, Descontado = c.Descontado + importe };
            var d = resultado[descuento];
            resultado[descuento] = d with { Saldo = d.Saldo + importe, Descontado = d.Descontado - importe };
        }
        foreach (var pedido in saldos.GroupBy(x => x.PedidoId))
        {
            var descuentos = pedido.Where(x => x.Saldo < 0).OrderBy(x => x.Fecha).ThenBy(x => x.CargoId).Select(x => x.CargoId).ToList();
            if (descuentos.Count == 0)
                continue;
            var cargos = pedido.Where(x => x.Saldo > 0).OrderBy(x => x.Fecha).ThenBy(x => x.CargoId).Select(x => x.CargoId).ToList();
            foreach (var d in descuentos)
            {
                // 1 · La oferta va primero al producto que la tuvo, hasta lo que le descontó.
                foreach (var id in cargos)
                {
                    var porcentaje = ofertas?.GetValueOrDefault(id) ?? 0;
                    var usar = Math.Min(Math.Min(-resultado[d].Saldo, resultado[id].Saldo), Consultas.Dinero(resultado[id].Importe * porcentaje / 100));
                    if (usar > 0)
                        Usar(id, d, usar);
                }
                // 2 · El resto (cupón, fidelización, resolución comercial) se reparte en proporción a lo que falta de cada uno;
                // el último absorbe el redondeo.
                var resto = -resultado[d].Saldo;
                var disponible = resto;
                var pendientes = cargos.Where(id => resultado[id].Saldo > 0).ToList();
                var pendiente = pendientes.Sum(id => resultado[id].Saldo);
                for (var k = 0; k < pendientes.Count && disponible > 0; k++)
                {
                    var id = pendientes[k];
                    var parte = k == pendientes.Count - 1 ? disponible : Consultas.Dinero(resto * resultado[id].Saldo / pendiente);
                    var usar = Math.Min(Math.Min(parte, disponible), resultado[id].Saldo);
                    if (usar > 0)
                        Usar(id, d, usar);
                    disponible -= usar;
                }
            }
        }
        return saldos.Select(x => resultado[x.CargoId]).ToList();
    }

    public Task<Guid> CargoServicio(CargoPeticion p) => unidad.Ejecutar(async () =>
    {
        Validar.Dinero(p.Importe);
        await PedidoVigente(p.PedidoId);
        Validar.FechaReal(p.PrestadoEn);
        var c = new Cargo { PedidoId = p.PedidoId, Tipo = TipoCargo.SERVICIO, AcuerdoServicio = p.AcuerdoServicio.Trim(), PrestadoEn = p.PrestadoEn, Concepto = p.Concepto.Trim(), Importe = p.Importe, Fecha = DateTime.UtcNow };
        db.Cargos.Add(c);
        auditoria.Registrar("CARGO_SERVICIO", "Cargo", c.Id);
        return c.Id;
    });

    public Task<bool> AnularCargo(Guid id, string motivo) => unidad.Ejecutar(async () =>
    {
        Validar.Motivo(motivo);
        var cargo = await db.Cargos.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Cargo no encontrado.", 404).ConDetalle("CargoId", null, "Cargo seleccionado");
        if (cargo.Anulado)
            throw new ReglaException("CARGO_ANULADO", "El cargo ya está anulado.").ConDetalle("CargoId", null, cargo is null ? "Cargo seleccionado" : "Cargo " + cargo.Concepto);
        await Anular(cargo, motivo);
        return true;
    });

    /// <summary>Anula un cargo vigente: no se anula el producto de un pedido confirmado ni un cargo con pagos aplicados.</summary>
    private async Task Anular(Cargo cargo, string motivo)
    {
        var id = cargo.Id;
        if (cargo.Tipo == TipoCargo.PRODUCTO && await db.Pedidos.AnyAsync(x => x.Id == cargo.PedidoId && x.EstadoComercial == EstadoComercial.CONFIRMADO))
            throw new ReglaException("CARGO_HISTORICO", "No se anula el producto de un pedido confirmado; resuelve primero el pedido.").ConDetalle("CargoId", null, cargo is null ? "Cargo seleccionado" : "Cargo " + cargo.Concepto);
        var pagosAplicados = await (from a in db.AplicacionesPago join p in db.Pagos on a.PagoId equals p.Id
            where a.CargoId == id && !p.Anulado select new { a.Importe, p.ReferenciaUnica }).ToListAsync();
        if (pagosAplicados.Count > 0)
            throw new ReglaException("CARGO_CON_PAGOS", $"El cargo tiene Bs {pagosAplicados.Sum(x => x.Importe).ToString("N2", Bolivia)} pagados. Anula primero los pagos {string.Join(", ", pagosAplicados.Select(x => x.ReferenciaUnica).Distinct())} o registra la resolución comercial.")
                .ConDetalle("CargoId", null, "Cargo " + cargo.Concepto);
        cargo.Anulado = true;
        cargo.MotivoAnulacion = motivo.Trim();
        auditoria.Registrar("ANULAR_CARGO", "Cargo", id);
    }

    /// <summary>
    /// Cargo: nunca se borra de la base, porque el saldo del pedido se explica con él. Uno anulado va a la papelera; uno
    /// vigente se anula primero con el mismo motivo (las reglas de siempre) y después va a la papelera. Con pagos aplicados
    /// no se elimina: CARGO_CON_PAGOS.
    /// </summary>
    public Task<EliminacionRespuesta> EliminarCargo(Guid id, string? motivo) => unidad.Ejecutar(async () =>
    {
        var cargo = await db.Cargos.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Cargo no encontrado.", 404);
        var texto = ServicioEliminacion.Motivo(motivo);
        if (cargo.EliminadoEn is null && !cargo.Anulado)
            await Anular(cargo, texto);
        return eliminacion.Eliminar(cargo, "Cargo", id, texto, ["pedido"]);
    });

    /// <summary>H-04 · Resolución comercial de una entrega OBSERVADA o de un pedido ya DESPACHADO: aceptar tal cual, descontar un
    /// importe (cargo AJUSTE negativo) o anular el cargo de un producto. La deuda cambia solo por este registro, con motivo y
    /// responsable; la entrega queda ENTREGADA (resuelta) y la operación se audita.</summary>
    public Task<bool> ResolverEntrega(Guid id, ResolucionPeticion p) => unidad.Ejecutar(async () =>
    {
        Validar.Motivo(p.Motivo);
        var motivo = p.Motivo.Trim();
        var entrega = await db.Entregas.SingleOrDefaultAsync(x => x.Id == id) ?? throw new ReglaException("NO_ENCONTRADO", "Entrega no encontrada.", 404).ConDetalle("EntregaId", null, "Entrega seleccionada");
        if (entrega.Estado is not (EstadoEntrega.OBSERVADA or EstadoEntrega.DESPACHADA))
            throw new ReglaException("RESOLUCION_NO_APLICA", "Solo se resuelve una entrega observada o un pedido ya despachado.").ConDetalle("Tipo", p.Tipo, "Operación de cobranza seleccionada");
        if (entrega.Version != p.VersionActual)
            throw new ReglaException("VERSION_CONFLICTO", "La entrega cambió; vuelve a revisarla.").ConDetalle("VersionActual", p.VersionActual, "Operación de cobranza seleccionada");
        var pedido = await PedidoVigente(entrega.PedidoId);
        string acuerdo;
        switch (p.Tipo)
        {
            case TipoResolucion.ACEPTAR:
                if (p.Importe is not null || p.CargoId is not null)
                    throw new ReglaException("RESOLUCION_INVALIDA", "Aceptar tal cual no lleva importe ni cargo.", 400).ConDetalle("Importe", p.Importe, "Pedido " + pedido.Codigo);
                acuerdo = "Acepta lo entregado tal cual";
                break;
            case TipoResolucion.DESCONTAR:
                if (p.CargoId is not null || p.Importe is null)
                    throw new ReglaException("RESOLUCION_INVALIDA", "Indica el importe a descontar.", 400).ConDetalle("Importe", p.Importe, "Pedido " + pedido.Codigo);
                Validar.Dinero(p.Importe.Value);
                var saldo = (await Saldos(pedidoId: pedido.Id)).Sum(x => x.Saldo);
                if (p.Importe.Value > saldo)
                    throw new ReglaException("DESCUENTO_MAYOR_AL_SALDO",
                        $"El descuento (Bs {p.Importe.Value.ToString("N2", Bolivia)}) no puede superar el saldo del pedido (Bs {saldo.ToString("N2", Bolivia)}).", 400).ConDetalle("Importe", p.Importe, "Pedido " + pedido.Codigo);
                db.Cargos.Add(new Cargo
                {
                    PedidoId = pedido.Id,
                    Tipo = TipoCargo.AJUSTE,
                    Concepto = "Descuento acordado · pedido " + pedido.Codigo,
                    AcuerdoServicio = motivo.Length > 300 ? motivo[..300] : motivo,
                    Importe = -p.Importe.Value,
                    Fecha = DateTime.UtcNow,
                    PrestadoEn = DateTime.UtcNow
                });
                acuerdo = $"Descuento de Bs {p.Importe.Value.ToString("N2", Bolivia)}";
                break;
            case TipoResolucion.ANULAR_CARGO:
                if (p.Importe is not null || p.CargoId is null)
                    throw new ReglaException("RESOLUCION_INVALIDA", "Elige el cargo del producto que se anula.", 400).ConDetalle("CargoId", p.CargoId, "Pedido " + pedido.Codigo);
                var cargo = await db.Cargos.SingleOrDefaultAsync(x => x.Id == p.CargoId && x.PedidoId == pedido.Id && x.Tipo == TipoCargo.PRODUCTO && !x.Anulado)
                    ?? throw new ReglaException("CARGO_INVALIDO", "El cargo no es un producto vigente de este pedido.", 400).ConDetalle("CargoId", p.CargoId, "Pedido " + pedido.Codigo);
                if (await db.AplicacionesPago.AnyAsync(x => x.CargoId == cargo.Id && db.Pagos.Any(pg => pg.Id == x.PagoId && !pg.Anulado)))
                    throw new ReglaException("CARGO_CON_PAGOS", "El cargo tiene pagos o señas aplicados; anula esos pagos o descuenta un importe.").ConDetalle("CargoId", p.CargoId, "Pedido " + pedido.Codigo);
                cargo.Anulado = true;
                cargo.MotivoAnulacion = "Resolución comercial: " + motivo;
                acuerdo = $"Se anula el cargo «{cargo.Concepto}»";
                break;
            default:
                throw new ReglaException("RESOLUCION_INVALIDA", "Tipo de resolución desconocido.", 400).ConDetalle("Tipo", p.Tipo, "Pedido " + pedido.Codigo);
        }
        entrega.Estado = EstadoEntrega.ENTREGADA;
        // Texto para el cliente y el equipo: qué se acordó en palabras, no el código del tipo (ACEPTAR, DESCONTAR...).
        entrega.ResolucionComercial = acuerdo + ": " + motivo;
        entrega.ResueltaEn = DateTime.UtcNow;
        entrega.ResueltaPorId = actor.Id;
        entrega.Version++;
        auditoria.Registrar("RESOLVER_ENTREGA " + p.Tipo + ": " + motivo, "Entrega", entrega.Id);
        // Sprint 6: resuelta la entrega, la nota de venta sale sola.
        await notas.EmitirAutomatica(entrega.PedidoId);
        return true;
    });

    public Task<Guid> Condicion(Guid id, CondicionPeticion p) => unidad.Ejecutar(async () =>
    {
        var pedido = await PedidoVigente(id);
        if (await db.Entregas.AnyAsync(x => x.PedidoId == id && x.Estado != EstadoEntrega.PREPARADA))
            throw new ReglaException("CONDICION_HISTORICA", "No se sustituye el acuerdo de un pedido ya despachado.").ConDetalle("Modalidad", p.Modalidad, "Pedido " + pedido.Codigo);
        if (p.Modalidad == FormaPago.CREDITO_ACORDADO)
        {
            Validar.Dinero(p.ImporteAutorizado);
            if (p.Vencimiento is null)
                throw new ReglaException("VENCIMIENTO_REQUERIDO", "Acuerda el vencimiento, sin plazo por defecto.", 400).ConDetalle("Vencimiento", p.Vencimiento, "Pedido " + pedido.Codigo);
            // M-02: mensaje de negocio en lugar del técnico de Validar.Previstas.
            if (p.Vencimiento.Value.Kind != DateTimeKind.Utc || p.Vencimiento.Value <= DateTime.UtcNow)
                throw new ReglaException("VENCIMIENTO_INVALIDO", "El vencimiento tiene que ser posterior a hoy.", 400).ConDetalle("Vencimiento", p.Vencimiento, "Pedido " + pedido.Codigo);
            // H-06: el crédito autorizado no supera lo que el pedido debe.
            var saldo = (await Saldos(pedidoId: id)).Sum(x => x.Saldo);
            if (p.ImporteAutorizado > saldo)
                throw new ReglaException("CREDITO_MAYOR_AL_SALDO",
                    $"El crédito autorizado (Bs {p.ImporteAutorizado.ToString("N2", Bolivia)}) no puede superar el saldo del pedido (Bs {saldo.ToString("N2", Bolivia)}).", 400).ConDetalle("ImporteAutorizado", p.ImporteAutorizado, "Pedido " + pedido.Codigo);
        }
        else if (p.ImporteAutorizado != 0 || p.Vencimiento is not null)
            throw new ReglaException("CONDICION_INVALIDA", "Contado no lleva importe de crédito ni vencimiento.", 400).ConDetalle("Modalidad", p.Modalidad, "Pedido " + pedido.Codigo);
        if (p.Modalidad == FormaPago.CREDITO_ACORDADO)
        {
            // Sprint 6: quien tiene un crédito vencido sin pagar no recibe otro; puede comprar al contado.
            var vencida = await DeudaVencida(pedido.ClienteId, id);
            if (vencida.Saldo > 0)
                throw new ReglaException("CLIENTE_CON_DEUDA_VENCIDA",
                    $"El cliente tiene Bs {vencida.Saldo.ToString("N2", Bolivia)} de crédito vencido ({string.Join(", ", vencida.Pedidos)}). Cobra esa deuda antes de darle otro crédito; puede comprar al contado.", 409)
                    .ConDetalle("Modalidad", p.Modalidad, "Pedido " + pedido.Codigo);
            // Sprint 6 (observación de la defensa): para cobrar a crédito, el cliente deja una garantía de al menos el 30 %.
            var minima = Consultas.Dinero(p.ImporteAutorizado * ReglasNegocio.GarantiaMinimaCredito);
            var garantias = (await db.Garantias.Where(x => x.PedidoId == id && x.Estado == EstadoGarantia.VIGENTE).Select(x => x.Importe).ToListAsync()).Sum();
            if (garantias < minima)
                throw new ReglaException("GARANTIA_REQUERIDA",
                    $"Para vender a crédito registra una garantía de al menos Bs {minima.ToString("N2", Bolivia)} (30 % del crédito); hay Bs {garantias.ToString("N2", Bolivia)}.", 409)
                    .ConDetalle("ImporteAutorizado", p.ImporteAutorizado, "Pedido " + pedido.Codigo);
        }
        var anterior = await db.CondicionesPago.SingleOrDefaultAsync(x => x.PedidoId == id && x.Activa);
        if (anterior is not null)
        {
            anterior.Activa = false;
            await db.SaveChangesAsync();
        }
        var c = new CondicionPago
        {
            PedidoId = id,
            Modalidad = p.Modalidad,
            ImporteAutorizado = p.ImporteAutorizado,
            FechaAcuerdo = DateTime.UtcNow,
            Vencimiento = p.Vencimiento,
            ResponsableId = actor.Id,
            Activa = true
        };
        pedido.CondicionPago = p.Modalidad;
        db.CondicionesPago.Add(c);
        auditoria.Registrar("ACORDAR_CONDICION_SIN_COBRAR", "CondicionPago", c.Id);
        return c.Id;
    });

    /// <summary>Sprint 6 · Registra la garantía que deja el cliente para comprar a crédito.</summary>
    public Task<Guid> RegistrarGarantia(Guid pedidoId, GarantiaPeticion p) => unidad.Ejecutar(async () =>
    {
        var pedido = await PedidoVigente(pedidoId);
        Validar.Dinero(p.Importe);
        if (string.IsNullOrWhiteSpace(p.Descripcion))
            throw ReglaException.EnCampo("DESCRIPCION_REQUERIDA", "Describe la garantía: banco y número del cheque, bien prendado, etc.", "Descripcion");
        var g = new Garantia
        {
            PedidoId = pedido.Id,
            ClienteId = pedido.ClienteId,
            Tipo = p.Tipo,
            Importe = p.Importe,
            Descripcion = p.Descripcion.Trim(),
            Referencia = p.Referencia?.Trim() ?? "",
            Fecha = DateTime.UtcNow,
            ResponsableId = actor.Id
        };
        db.Garantias.Add(g);
        auditoria.Registrar("REGISTRAR_GARANTIA " + p.Tipo, "Garantia", g.Id);
        return g.Id;
    });

    /// <summary>Sprint 6 · Devuelve la garantía: solo con el pedido pagado del todo o cancelado.</summary>
    public Task<bool> DevolverGarantia(Guid id, string motivo) => unidad.Ejecutar(async () =>
    {
        Validar.Motivo(motivo);
        var g = await GarantiaVigente(id);
        var pedido = (await db.Pedidos.FindAsync(g.PedidoId))!;
        var saldo = await SaldoPedido(g.PedidoId);
        if (pedido.EstadoComercial != EstadoComercial.CANCELADO && saldo > 0)
            throw new ReglaException("GARANTIA_CON_SALDO", $"El pedido {pedido.Codigo} todavía debe Bs {saldo.ToString("N2", Bolivia)}: la garantía se devuelve al pagar todo.", 409)
                .ConDetalle("Id", id, "Garantía del pedido " + pedido.Codigo);
        Cerrar(g, EstadoGarantia.DEVUELTA, motivo);
        auditoria.Registrar("DEVOLVER_GARANTIA", "Garantia", g.Id);
        return true;
    });

    /// <summary>Sprint 6 · Ejecuta la garantía de un crédito vencido con saldo: se registra un pago por lo que cubre (hasta el
    /// saldo) y se aplica a los cargos del pedido.</summary>
    public Task<decimal> EjecutarGarantia(Guid id, string motivo) => unidad.Ejecutar(async () =>
    {
        Validar.Motivo(motivo);
        var g = await GarantiaVigente(id);
        var pedido = (await db.Pedidos.FindAsync(g.PedidoId))!;
        var condicion = await db.CondicionesPago.SingleOrDefaultAsync(x => x.PedidoId == g.PedidoId && x.Activa);
        var saldos = (await Saldos(pedidoId: g.PedidoId)).Where(x => x.Saldo > 0).OrderBy(x => x.Tipo).ThenBy(x => x.Concepto).ToList();
        var saldo = await SaldoPedido(g.PedidoId);
        if (condicion is null || condicion.Modalidad != FormaPago.CREDITO_ACORDADO || condicion.Vencimiento > DateTime.UtcNow || saldo <= 0)
            throw new ReglaException("GARANTIA_NO_EJECUTABLE", $"Solo se ejecuta la garantía de un crédito vencido con saldo; el pedido {pedido.Codigo} no lo está.", 409)
                .ConDetalle("Id", id, "Garantía del pedido " + pedido.Codigo);
        var cobrar = Math.Min(g.Importe, saldo);
        var pagoId = (await Pago(new PagoPeticion(pedido.ClienteId, cobrar, DateTime.UtcNow, "Garantía · " + g.Tipo.ToString().ToLowerInvariant(),
            Repartir(saldos, cobrar), string.IsNullOrWhiteSpace(g.Referencia) ? null : g.Referencia))).Id;
        g.PagoId = pagoId;
        Cerrar(g, EstadoGarantia.EJECUTADA, motivo + (g.Importe > cobrar ? $" · Bs {(g.Importe - cobrar).ToString("N2", Bolivia)} a devolver al cliente" : ""));
        auditoria.Registrar("EJECUTAR_GARANTIA", "Garantia", g.Id);
        return cobrar;
    });

    private async Task<Garantia> GarantiaVigente(Guid id)
    {
        var g = await db.Garantias.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Garantía no encontrada.", 404);
        if (g.Estado != EstadoGarantia.VIGENTE)
            throw new ReglaException("GARANTIA_CERRADA", "La garantía ya fue " + (g.Estado == EstadoGarantia.DEVUELTA ? "devuelta." : "ejecutada."), 409);
        return g;
    }

    private void Cerrar(Garantia g, EstadoGarantia estado, string motivo)
    {
        g.Estado = estado;
        g.CerradaEn = DateTime.UtcNow;
        g.CerradaPorId = actor.Id;
        g.MotivoCierre = motivo.Trim();
    }

    public async Task AutorizarDespacho(Guid id)
    {
        var condicion = await db.CondicionesPago.SingleOrDefaultAsync(x => x.PedidoId == id && x.Activa)
            ?? throw new ReglaException("CONDICION_PENDIENTE", "Registra primero la condición acordada de esta operación.").ConDetalle("CondicionPago", null, "Operación de cobranza seleccionada");
        var saldo = (await Saldos(pedidoId: id)).Sum(x => x.Saldo);
        estrategias.Para(condicion.Modalidad).Validar(condicion, saldo);
    }

    /// <summary>Registra un pago. El número (REC-…) lo pone el sistema. Sin aplicaciones, el importe se reparte solo entre los
    /// cargos con saldo, del más antiguo al más nuevo (los del pedido indicado, si se indica uno).</summary>
    public Task<PagoRegistrado> Pago(PagoPeticion p) => unidad.Ejecutar(async () =>
    {
        Validar.Dinero(p.Importe);
        Validar.FechaReal(p.Fecha);
        if (p.ClaveOperacion is { } clave && clave != Guid.Empty
            && await db.Pagos.AsNoTracking().Where(x => x.ClaveOperacion == clave).Select(x => new { x.Id, x.ReferenciaUnica, x.ClienteId, x.Importe, x.Tipo })
                .FirstOrDefaultAsync() is { } previo)
        {
            if (previo.ClienteId != p.ClienteId || previo.Importe != p.Importe || previo.Tipo != TipoPago.PAGO)
                throw new ReglaException("CLAVE_REUTILIZADA", "Este formulario ya registró otro pago. Vuelve a abrirlo para registrar uno nuevo.", 409);
            return new PagoRegistrado(previo.Id, previo.ReferenciaUnica, previo.Importe, [], true);
        }
        if (!await db.Clientes.AnyAsync(x => x.Id == p.ClienteId))
            throw new ReglaException("NO_ENCONTRADO", "Cliente no encontrado.", 404).ConDetalle("ClienteId", p.ClienteId, "Cliente seleccionado");
        var saldos = await Saldos(p.ClienteId);
        List<AplicacionPeticion> aplicaciones;
        if (p.Aplicaciones is { Count: > 0 })
        {
            if (p.Aplicaciones.Sum(x => x.Importe) != p.Importe || p.Aplicaciones.Select(x => x.CargoId).Distinct().Count() != p.Aplicaciones.Count)
                throw new ReglaException("APLICACIONES_INVALIDAS", "Distribuye exactamente el pago entre cargos distintos.", 400).ConDetalle("Importe", p.Importe, "Operación de cobranza seleccionada");
            aplicaciones = p.Aplicaciones;
        }
        else
        {
            var alcance = saldos.Where(x => p.PedidoId == null || x.PedidoId == p.PedidoId).ToList();
            var deuda = alcance.Sum(x => x.Saldo);
            if (deuda <= 0)
                throw ReglaException.EnCampo("SIN_SALDO", p.PedidoId is null ? "El cliente no tiene saldo pendiente." : "Ese pedido no tiene saldo pendiente.", "Importe", p.Importe, 409);
            if (p.Importe > deuda)
                throw ReglaException.EnCampo("PAGO_MAYOR_AL_SALDO",
                    $"{(p.PedidoId is null ? "El cliente debe" : "El pedido debe")} Bs {deuda.ToString("N2", Bolivia)}; el pago no puede ser mayor.", "Importe", p.Importe);
            aplicaciones = Repartir(alcance, p.Importe);
        }
        await ComprobanteLibre(p.Comprobante, p.Medio);
        var pago = new Pago
        {
            ClienteId = p.ClienteId,
            ReferenciaUnica = await codigos.SiguienteAsync("REC"),
            Comprobante = p.Comprobante?.Trim() ?? "",
            ClaveOperacion = p.ClaveOperacion == Guid.Empty ? null : p.ClaveOperacion,
            Importe = p.Importe,
            Fecha = p.Fecha,
            Medio = p.Medio.Trim(),
            Tipo = TipoPago.PAGO,
            ResponsableId = actor.Id
        };
        foreach (var a in aplicaciones)
        {
            var indice = aplicaciones.IndexOf(a);
            Validar.Dinero(a.Importe, $"Aplicaciones[{indice}].Importe");
            var cargo = saldos.SingleOrDefault(x => x.CargoId == a.CargoId);
            if (cargo is null || cargo.Saldo < a.Importe)
                throw new ReglaException("APLICACION_NO_VALIDA", cargo is null
                    ? "El cargo seleccionado no pertenece a este cliente o ya no está vigente. Selecciona un cargo de su cuenta."
                    : $"El cargo “{cargo.Concepto}” tiene Bs {cargo.Saldo.ToString("N2", Bolivia)} de saldo; intentas aplicar Bs {a.Importe.ToString("N2", Bolivia)}. Reduce el importe o revisa el cargo.")
                    .ConDetalle($"Aplicaciones[{indice}].Importe", a.Importe, $"Pago de Bs {p.Importe.ToString("N2", Bolivia)}");
            db.AplicacionesPago.Add(new AplicacionPago { PagoId = pago.Id, CargoId = a.CargoId, Importe = a.Importe, Fecha = DateTime.UtcNow });
        }
        db.Pagos.Add(pago);
        auditoria.Registrar("REGISTRAR_PAGO " + pago.ReferenciaUnica, "Pago", pago.Id);
        return new PagoRegistrado(pago.Id, pago.ReferenciaUnica, pago.Importe, aplicaciones);
    });

    /// <summary>El mismo comprobante del banco (transferencia, QR o cheque) no se registra dos veces con el mismo medio: sería
    /// cobrar dos veces la misma operación.</summary>
    private async Task ComprobanteLibre(string? comprobante, string medio)
    {
        if (string.IsNullOrWhiteSpace(comprobante))
            return;
        var c = comprobante.Trim();
        var m = medio.Trim();
        var previo = await db.Pagos.AsNoTracking().Where(x => !x.Anulado && x.Comprobante == c && x.Medio == m)
            .Select(x => x.ReferenciaUnica).FirstOrDefaultAsync();
        if (previo is not null)
            throw ReglaException.EnCampo("COMPROBANTE_REPETIDO",
                $"El comprobante {c} ({m}) ya está registrado en el recibo {previo}. Revisa que no sea el mismo pago.", "Comprobante", c, 409);
    }

    /// <summary>Reparte un importe entre los cargos con saldo, del más antiguo al más nuevo (dentro de un pedido, primero los
    /// productos y después los servicios).</summary>
    public static List<AplicacionPeticion> Repartir(IEnumerable<SaldoCargo> saldos, decimal importe)
    {
        var aplicaciones = new List<AplicacionPeticion>();
        var resto = importe;
        foreach (var c in saldos.Where(x => x.Saldo > 0).OrderBy(x => x.Fecha).ThenBy(x => x.PedidoId).ThenBy(x => x.Tipo).ThenBy(x => x.Concepto))
        {
            if (resto <= 0)
                break;
            var parte = Math.Min(c.Saldo, resto);
            aplicaciones.Add(new AplicacionPeticion(c.CargoId, parte));
            resto -= parte;
        }
        return aplicaciones;
    }

    public Task<SenaRegistrada> Sena(SenaPeticion p) => unidad.Ejecutar(async () =>
    {
        Validar.Dinero(p.Importe);
        Validar.FechaReal(p.Fecha);
        if (p.ClaveOperacion is { } clave && clave != Guid.Empty
            && await (from pg in db.Pagos.AsNoTracking() join sn in db.Senas on pg.Id equals sn.PagoId
                      where pg.ClaveOperacion == clave select new { sn.Id, sn.PedidoId, pg.Importe, PagoId = pg.Id, pg.ReferenciaUnica }).FirstOrDefaultAsync() is { } previa)
        {
            if (previa.PedidoId != p.PedidoId || previa.Importe != p.Importe)
                throw new ReglaException("CLAVE_REUTILIZADA", "Este formulario ya registró otra seña. Vuelve a abrirlo para registrar una nueva.", 409);
            return new SenaRegistrada(previa.Id, previa.PagoId, previa.ReferenciaUnica, true);
        }
        var pedido = await PedidoVigente(p.PedidoId);
        // H-07 (decisión del equipo): la seña no supera el saldo del pedido, descontadas las señas que aún esperan aplicarse.
        var saldo = (await Saldos(pedidoId: pedido.Id)).Sum(x => x.Saldo);
        var senasPendientes = await (from s in db.Senas
                                     join pg in db.Pagos on s.PagoId equals pg.Id
                                     where s.PedidoId == pedido.Id && s.ResueltaEn == null && !pg.Anulado
                                         && !db.AplicacionesPago.Any(a => a.SenaId == s.Id)
                                     select pg.Importe).ToListAsync();
        var disponible = saldo - senasPendientes.Sum();
        if (p.Importe > disponible)
            throw new ReglaException("SENA_MAYOR_AL_SALDO",
                $"La seña (Bs {p.Importe.ToString("N2", Bolivia)}) no puede superar el saldo del pedido sin señas pendientes (Bs {Math.Max(disponible, 0).ToString("N2", Bolivia)}).", 400).ConDetalle("Importe", p.Importe, "Pedido " + pedido.Codigo);
        await ComprobanteLibre(p.Comprobante, p.Medio);
        var pago = new Pago
        {
            ClienteId = pedido.ClienteId,
            ReferenciaUnica = await codigos.SiguienteAsync("REC"),
            Comprobante = p.Comprobante?.Trim() ?? "",
            ClaveOperacion = p.ClaveOperacion == Guid.Empty ? null : p.ClaveOperacion,
            Importe = p.Importe,
            Fecha = p.Fecha,
            Medio = p.Medio.Trim(),
            Tipo = TipoPago.SENA,
            ResponsableId = actor.Id
        };
        var sena = new Sena { PedidoId = pedido.Id, PagoId = pago.Id };
        db.Pagos.Add(pago);
        db.Senas.Add(sena);
        auditoria.Registrar("RECIBIR_SENA " + pago.ReferenciaUnica, "Sena", sena.Id);
        return new SenaRegistrada(sena.Id, pago.Id, pago.ReferenciaUnica);
    });

    public Task<bool> AplicarSena(Guid id, Guid cargoId) => unidad.Ejecutar(async () =>
    {
        var sena = await db.Senas.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Seña no encontrada.", 404).ConDetalle("Id", null, "Seña seleccionada");
        if (sena.ResueltaEn is not null || await db.AplicacionesPago.AnyAsync(x => x.SenaId == id))
            throw new ReglaException("SENA_YA_RESUELTA", "La seña ya se aplicó o tiene un acuerdo de resolución.").ConDetalle("Motivo", null, "Operación de cobranza seleccionada");
        var pago = (await db.Pagos.FindAsync(sena.PagoId))!;
        if (pago.Anulado)
            throw new ReglaException("PAGO_ANULADO", "El pago está anulado.").ConDetalle("Motivo", null, "Pago " + pago.ReferenciaUnica);
        var cargo = (await Saldos(pedidoId: sena.PedidoId)).SingleOrDefault(x => x.CargoId == cargoId);
        if (cargo is null || cargo.Saldo < pago.Importe)
            throw new ReglaException("APLICACION_NO_VALIDA", "El cargo del pedido debe cubrir la seña completa.").ConDetalle("Importe", null, cargo is null ? "Cargo seleccionado" : "Cargo " + cargo.Concepto);
        db.AplicacionesPago.Add(new AplicacionPago { SenaId = id, PagoId = pago.Id, CargoId = cargoId, Importe = pago.Importe, Fecha = DateTime.UtcNow });
        auditoria.Registrar("APLICAR_SENA", "Sena", id);
        return true;
    });

    public Task<bool> ResolverSena(Guid id, string motivo) => ResolverSena(id, new ResolucionSenaPeticion(motivo));

    public Task<bool> ResolverSena(Guid id, ResolucionSenaPeticion p) => unidad.Ejecutar(async () =>
    {
        Validar.Motivo(p.Motivo);
        var sena = await db.Senas.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Seña no encontrada.", 404).ConDetalle("Id", null, "Seña seleccionada");
        if (sena.ResueltaEn is not null)
            throw new ReglaException("SENA_YA_RESUELTA", "La seña ya tiene un acuerdo de resolución.").ConDetalle("Motivo", null, "Operación de cobranza seleccionada");
        var pago = (await db.Pagos.FindAsync(sena.PagoId))!;
        if (pago.Anulado)
            throw new ReglaException("PAGO_ANULADO", "El pago está anulado.").ConDetalle("Motivo", null, "Pago " + pago.ReferenciaUnica);
        var devolucion = p.ImporteDevuelto is not null || p.FechaDevolucion is not null
            || !string.IsNullOrWhiteSpace(p.MedioDevolucion) || !string.IsNullOrWhiteSpace(p.ReferenciaDevolucion);
        if (devolucion)
        {
            if (await db.AplicacionesPago.AnyAsync(x => x.SenaId == id))
                throw ReglaException.EnCampo("SENA_APLICADA", "Esta seña ya se aplicó a un cargo. No se puede registrar su devolución sin resolver antes esa aplicación.", "ImporteDevuelto", estado: 409);
            if (p.ImporteDevuelto is not { } importe)
                throw ReglaException.EnCampo("IMPORTE_REQUERIDO", "Indica el importe que realmente se devolvió.", "ImporteDevuelto");
            Validar.Dinero(importe, "ImporteDevuelto");
            if (importe > pago.Importe)
                throw ReglaException.EnCampo("DEVOLUCION_MAYOR_A_SENA", "La devolución no puede superar el importe recibido de la seña.", "ImporteDevuelto", importe);
            if (p.FechaDevolucion is not { } fecha)
                throw ReglaException.EnCampo("FECHA_REQUERIDA", "Indica cuándo se realizó la devolución.", "FechaDevolucion");
            Validar.FechaReal(fecha, "FechaDevolucion");
            if (fecha < pago.Fecha)
                throw ReglaException.EnCampo("FECHA_INVALIDA", "La devolución no puede ser anterior a la recepción de la seña.", "FechaDevolucion", fecha);
            if (string.IsNullOrWhiteSpace(p.MedioDevolucion) || p.MedioDevolucion.Length > 80)
                throw ReglaException.EnCampo("MEDIO_REQUERIDO", "Indica el medio de la devolución (hasta 80 caracteres).", "MedioDevolucion");
            if (string.IsNullOrWhiteSpace(p.ReferenciaDevolucion) || p.ReferenciaDevolucion.Length > 80)
                throw ReglaException.EnCampo("REFERENCIA_REQUERIDA", "Indica el recibo o comprobante de la devolución (hasta 80 caracteres).", "ReferenciaDevolucion");
            sena.ImporteDevuelto = importe;
            sena.FechaDevolucion = fecha;
            sena.MedioDevolucion = p.MedioDevolucion.Trim();
            sena.ReferenciaDevolucion = p.ReferenciaDevolucion.Trim();
            sena.ResponsableDevolucionId = actor.Id;
        }
        sena.ResueltaEn = DateTime.UtcNow;
        sena.AcuerdoResolucion = p.Motivo.Trim();
        auditoria.Registrar(devolucion ? "REGISTRAR_DEVOLUCION_SENA" : "ACUERDO_SENA_SIN_DEVOLUCION_AUTOMATICA", "Sena", id);
        return true;
    });

    public Task<bool> AnularPago(Guid id, string motivo) => unidad.Ejecutar(async () =>
    {
        Validar.Motivo(motivo);
        var pago = await db.Pagos.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Pago no encontrado.", 404).ConDetalle("Id", null, "Pago seleccionado");
        if (pago.Tipo == TipoPago.SENA)
            throw new ReglaException("SENA_REQUIERE_ACUERDO", "Una seña requiere acuerdo explícito; no se anula automáticamente.").ConDetalle("Motivo", null, "Pago " + pago.ReferenciaUnica);
        if (pago.Anulado)
            throw new ReglaException("PAGO_ANULADO", "El pago ya está anulado.").ConDetalle("Motivo", null, "Pago " + pago.ReferenciaUnica);
        Anular(pago, motivo);
        return true;
    });

    private void Anular(Pago pago, string motivo)
    {
        pago.Anulado = true;
        pago.MotivoAnulacion = motivo.Trim();
        auditoria.Registrar("ANULAR_PAGO", "Pago", pago.Id);
    }

    /// <summary>
    /// Pago: sin aplicaciones ni seña se borra de la base. Con aplicaciones va a la papelera; si está vigente se anula antes
    /// con el mismo motivo (el saldo de los cargos vuelve). El pago de una seña no se elimina aquí: SENA_REQUIERE_ACUERDO
    /// (se resuelve y se elimina la seña).
    /// </summary>
    public Task<EliminacionRespuesta> EliminarPago(Guid id, string? motivo) => unidad.Ejecutar(async () =>
    {
        var pago = await db.Pagos.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Pago no encontrado.", 404);
        var texto = ServicioEliminacion.Motivo(motivo);
        if (pago.Tipo == TipoPago.SENA)
            throw new ReglaException("SENA_REQUIERE_ACUERDO",
                $"El pago {pago.ReferenciaUnica} es una seña. Registra su acuerdo de resolución y elimina la seña desde Señas.",
                409, new { campo = "id", valor = pago.ReferenciaUnica, motivo = "Seña" });
        var aplicaciones = await db.AplicacionesPago.Where(x => x.PagoId == id).ToListAsync();
        var vinculos = ServicioEliminacion.Vinculos((aplicaciones.Count > 0, "aplicaciones a cargos"));
        if (vinculos.Length > 0 && pago.EliminadoEn is null && !pago.Anulado)
            Anular(pago, texto);
        return eliminacion.Eliminar(pago, "Pago", id, texto, vinculos);
    });

    /// <summary>
    /// Seña: nunca se borra de la base, porque su pago y el pedido la nombran. Una resuelta (con acuerdo) o ya aplicada a un
    /// cargo va a la papelera y su pago deja de verse en Cobranza. Una seña sin resolver no se elimina: SENA_SIN_RESOLVER.
    /// </summary>
    public Task<EliminacionRespuesta> EliminarSena(Guid id, string? motivo) => unidad.Ejecutar(async () =>
    {
        var sena = await db.Senas.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Seña no encontrada.", 404);
        var pago = (await db.Pagos.FindAsync(sena.PagoId))!;
        var aplicada = await db.AplicacionesPago.AnyAsync(x => x.SenaId == id);
        if (sena.ResueltaEn is null && !aplicada && !pago.Anulado)
            throw new ReglaException("SENA_SIN_RESOLVER",
                $"La seña {pago.ReferenciaUnica} de Bs {pago.Importe.ToString("N2", Bolivia)} no está resuelta. Aplícala a un cargo o registra su acuerdo de resolución primero.",
                409, new { campo = "id", valor = pago.ReferenciaUnica, motivo = "Sin resolver" });
        var vinculos = ServicioEliminacion.Vinculos((true, "pago"), (aplicada, "aplicación a un cargo"));
        return eliminacion.Eliminar(sena, "Sena", id, motivo, vinculos);
    });

    public Task<Guid> CrearSeguimiento(Guid condicionId, DateTime proximaFecha) => unidad.Ejecutar(async () =>
    {
        var condicion = await db.CondicionesPago.FindAsync(condicionId)
            ?? throw new ReglaException("NO_ENCONTRADO", "Condición de pago no encontrada.", 404).ConDetalle("Id", null, "Condición de pago seleccionada");
        if (condicion.Modalidad != FormaPago.CREDITO_ACORDADO)
            throw new ReglaException("CONDICION_DE_CONTADO", "El seguimiento solo nace si la condición de pago es a crédito.", 400).ConDetalle("CondicionId", null, "Operación de cobranza seleccionada");
        var saldo = await SaldoPedido(condicion.PedidoId);
        if (saldo <= 0)
            throw new ReglaException("SIN_SALDO", "No hay saldo pendiente para abrir el seguimiento.").ConDetalle("CondicionId", null, "Operación de cobranza seleccionada");
        var seguimiento = new SeguimientoCobro
        {
            CondicionPagoId = condicion.Id,
            ProximaFecha = Consultas.Utc(proximaFecha),
            Estado = EstadoSeguimiento.PENDIENTE
        };
        db.SeguimientosCobro.Add(seguimiento);
        auditoria.Registrar("CREAR_SEGUIMIENTO_COBRO", "SeguimientoCobro", seguimiento.Id);
        return seguimiento.Id;
    });

    public Task<EstadoSeguimiento> RegistrarGestion(Guid id, string resultado, DateTime? proximaFecha) => unidad.Ejecutar(async () =>
    {
        if (string.IsNullOrWhiteSpace(resultado))
            throw new ReglaException("DATOS_INVALIDOS", "Indica el resultado de la gestión.", 400).ConDetalle("Resultado", null, "Operación de cobranza seleccionada");
        var seguimiento = await db.SeguimientosCobro.FindAsync(id)
            ?? throw new ReglaException("NO_ENCONTRADO", "Seguimiento no encontrado.", 404).ConDetalle("Id", null, "Seguimiento seleccionado");
        if (seguimiento.Estado == EstadoSeguimiento.CERRADO)
            throw new ReglaException("SEGUIMIENTO_CERRADO", "Un seguimiento cerrado no admite modificaciones.", 400).ConDetalle("Resultado", null, "Operación de cobranza seleccionada");
        if (seguimiento.Estado != EstadoSeguimiento.PENDIENTE)
            throw new ReglaException("TRANSICION_INVALIDA", "Solo un seguimiento pendiente admite una gestión.", 400).ConDetalle("Id", null, "Operación de cobranza seleccionada");
        seguimiento.Estado = EstadoSeguimiento.REALIZADO;
        seguimiento.FechaGestion = DateTime.UtcNow;
        seguimiento.Resultado = resultado.Trim();
        var condicion = (await db.CondicionesPago.FindAsync(seguimiento.CondicionPagoId))!;
        var saldo = await SaldoPedido(condicion.PedidoId);
        if (saldo <= 0)
            seguimiento.Estado = EstadoSeguimiento.CERRADO;
        else
        {
            if (proximaFecha is null)
                throw new ReglaException("PROXIMA_FECHA_REQUERIDA", "Con saldo pendiente indica la próxima fecha de gestión.", 400).ConDetalle("ProximaFecha", null, "Operación de cobranza seleccionada");
            seguimiento.ProximaFecha = Consultas.Utc(proximaFecha.Value);
            seguimiento.Estado = EstadoSeguimiento.PENDIENTE;
        }
        auditoria.Registrar("REGISTRAR_GESTION_COBRO", "SeguimientoCobro", id);
        return seguimiento.Estado;
    });

    public Task<bool> CerrarSeguimiento(Guid id) => unidad.Ejecutar(async () =>
    {
        var seguimiento = await db.SeguimientosCobro.FindAsync(id)
            ?? throw new ReglaException("NO_ENCONTRADO", "Seguimiento no encontrado.", 404).ConDetalle("Id", null, "Seguimiento seleccionado");
        if (seguimiento.Estado == EstadoSeguimiento.CERRADO)
            throw new ReglaException("SEGUIMIENTO_CERRADO", "Un seguimiento cerrado no admite modificaciones.", 400).ConDetalle("Resultado", null, "Operación de cobranza seleccionada");
        var condicion = (await db.CondicionesPago.FindAsync(seguimiento.CondicionPagoId))!;
        if (await SaldoPedido(condicion.PedidoId) > 0)
            throw new ReglaException("SALDO_PENDIENTE", "No se cierra el seguimiento mientras el pedido conserva saldo.", 400).ConDetalle("Resultado", null, "Operación de cobranza seleccionada");
        seguimiento.Estado = EstadoSeguimiento.CERRADO;
        auditoria.Registrar("CERRAR_SEGUIMIENTO_COBRO", "SeguimientoCobro", id);
        return true;
    });

    /// <summary>
    /// Seguimiento de cobro: sin gestiones registradas se borra de la base. Uno cerrado con gestiones va a la papelera.
    /// Uno abierto con gestiones no se elimina: SEGUIMIENTO_CON_GESTIONES (cerrarlo primero, cuando el saldo quede en cero).
    /// </summary>
    public Task<EliminacionRespuesta> EliminarSeguimiento(Guid id, string? motivo) => unidad.Ejecutar(async () =>
    {
        var seguimiento = await db.SeguimientosCobro.FindAsync(id)
            ?? throw new ReglaException("NO_ENCONTRADO", "Seguimiento no encontrado.", 404);
        var gestiones = seguimiento.FechaGestion is not null;
        if (gestiones && seguimiento.Estado != EstadoSeguimiento.CERRADO)
            throw new ReglaException("SEGUIMIENTO_CON_GESTIONES",
                $"El seguimiento ya tiene gestiones registradas (la última, {seguimiento.FechaGestion!.Value.AddHours(-4):dd/MM/yyyy HH:mm}) y sigue abierto. Ciérralo primero.",
                409, new { campo = "id", valor = id, motivo = "Abierto con gestiones" });
        return eliminacion.Eliminar(seguimiento, "SeguimientoCobro", id, motivo, ServicioEliminacion.Vinculos((gestiones, "gestiones de cobro")));
    });

    /// <summary>Sprint 6 · Saldo de los créditos vencidos del cliente (sin contar el pedido indicado) y sus códigos de pedido.</summary>
    public async Task<(decimal Saldo, List<string> Pedidos)> DeudaVencida(Guid clienteId, Guid? excepto = null)
    {
        var ahora = DateTime.UtcNow;
        var vencidos = await (from c in db.CondicionesPago
                              join pe in db.Pedidos on c.PedidoId equals pe.Id
                              where c.Activa && c.Modalidad == FormaPago.CREDITO_ACORDADO && c.Vencimiento < ahora
                                    && pe.ClienteId == clienteId && pe.Id != excepto && pe.EstadoComercial != EstadoComercial.CANCELADO
                              select new { pe.Id, pe.Codigo }).ToListAsync();
        if (vencidos.Count == 0)
            return (0, []);
        var saldos = (await Saldos(clienteId: clienteId)).Where(s => vencidos.Any(v => v.Id == s.PedidoId)).ToList();
        var conDeuda = vencidos.Where(v => saldos.Where(s => s.PedidoId == v.Id).Sum(s => s.Saldo) > 0).Select(v => v.Codigo).ToList();
        return (conDeuda.Count == 0 ? 0 : saldos.Where(s => vencidos.Any(v => v.Id == s.PedidoId && conDeuda.Contains(v.Codigo))).Sum(s => s.Saldo), conDeuda);
    }

    /// <summary>Sprint 6 · Recordatorios de cobro: créditos con saldo vencidos o que vencen en los próximos días, con el mensaje
    /// y el enlace de WhatsApp listos para enviar.</summary>
    public async Task<List<RecordatorioCobro>> Recordatorios(int dias)
    {
        var ahora = DateTime.UtcNow;
        var limite = ahora.AddDays(Math.Clamp(dias, 0, 60));
        var creditos = await (from c in db.CondicionesPago
                              join pe in db.Pedidos on c.PedidoId equals pe.Id
                              join cl in db.Clientes on pe.ClienteId equals cl.Id
                              where c.Activa && c.Modalidad == FormaPago.CREDITO_ACORDADO && c.Vencimiento != null && c.Vencimiento <= limite
                                    && pe.EstadoComercial != EstadoComercial.CANCELADO && pe.EliminadoEn == null
                              select new { CondicionId = c.Id, PedidoId = pe.Id, pe.Codigo, ClienteId = cl.Id, cl.Nombre, cl.Telefono, Vencimiento = c.Vencimiento!.Value }).ToListAsync();
        var ids = creditos.Select(x => x.PedidoId).ToList();
        var saldos = (await Saldos()).Where(s => ids.Contains(s.PedidoId)).GroupBy(s => s.PedidoId).ToDictionary(g => g.Key, g => g.Sum(s => s.Saldo));
        var textoVencido = await plantillas.Texto("COBRO_VENCIDO");
        var textoPorVencer = await plantillas.Texto("COBRO_POR_VENCER");
        return creditos.Where(c => saldos.GetValueOrDefault(c.PedidoId) > 0).Select(c =>
        {
            var saldo = saldos[c.PedidoId];
            var vencido = c.Vencimiento < ahora;
            var fecha = HoraBolivia.Local(c.Vencimiento).ToString("dd/MM/yyyy");
            // Sprint 6 · El texto sale de las plantillas de WhatsApp, que el negocio puede cambiar.
            var mensaje = ServicioPlantillas.Aplicar(vencido ? textoVencido : textoPorVencer, new Dictionary<string, string>
                { ["cliente"] = c.Nombre, ["pedido"] = c.Codigo, ["fecha"] = fecha, ["saldo"] = saldo.ToString("N2", Bolivia) });
            var telefono = TelefonoWhatsApp(c.Telefono);
            return new RecordatorioCobro(c.CondicionId, c.PedidoId, c.Codigo, c.ClienteId, c.Nombre, c.Telefono, c.Vencimiento, saldo,
                vencido ? "VENCIDO" : "POR_VENCER", vencido ? (int)(ahora - c.Vencimiento).TotalDays : 0, mensaje,
                telefono is null ? null : $"https://wa.me/{telefono}?text={Uri.EscapeDataString(mensaje)}");
        }).OrderByDescending(x => x.Estado == "VENCIDO").ThenBy(x => x.Vencimiento).ToList();
    }

    /// <summary>Número para wa.me: solo dígitos y con el código de Bolivia (591) si el teléfono es local de 8 dígitos.</summary>
    public static string? TelefonoWhatsApp(string telefono)
    {
        var digitos = new string((telefono ?? "").Where(char.IsDigit).ToArray());
        if (digitos.Length == 8)
            return "591" + digitos;
        return digitos.Length >= 10 && digitos.Length <= 15 ? digitos : null;
    }

    private async Task<decimal> SaldoPedido(Guid pedidoId) => (await Saldos(pedidoId: pedidoId)).Sum(x => x.Saldo);

    private async Task<Pedido> PedidoVigente(Guid id)
    {
        var pedido = await db.Pedidos.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Pedido no encontrado.", 404).ConDetalle("PedidoId", null, "Pedido seleccionado");
        if (pedido.EstadoComercial != EstadoComercial.CONFIRMADO)
            throw new ReglaException("PEDIDO_NO_VIGENTE", "El pedido no está confirmado.").ConDetalle("PedidoId", null, "Pedido " + pedido.Codigo);
        return pedido;
    }
}
