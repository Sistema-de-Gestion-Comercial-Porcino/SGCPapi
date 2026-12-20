using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Contratos.Respuestas;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Entidades;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Seguridad;

namespace SGCP.Api.Servicios;

/// <summary>Resultado de la reserva automática de una línea de pedido.</summary>
public record LineaReservada(Guid DetallePedidoId, Guid PedidoId, string Pedido, Guid ProductoId, string Producto, string Unidad,
    decimal Cantidad, decimal Reservado, decimal Falta, decimal ReservadoAhora, bool PesoAjustado);

public class ServicioInventario(SgcpContext db, UnidadTrabajo unidad, ActorActual actor, ServicioAuditoria auditoria,
    ServicioEliminacion eliminacion, ServicioCamaras camaras, ServicioFidelidad fidelidad, GeneradorCodigo codigos, ServicioPromociones promociones)
{
    public async Task<Lote> LoteApto(Guid id)
    {
        var lote = await db.Lotes.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Lote no encontrado.", 404).ConDetalle("LoteId", null, "Lote seleccionado");
        Validar.NoEliminado(lote, $"El lote {lote.Codigo}", "loteId");
        if (lote.Estado != EstadoLote.APTO || lote.Vencimiento <= DateTime.UtcNow)
            throw new ReglaException("LOTE_NO_APTO", "El lote está bloqueado o vencido.").ConDetalle("LoteId", null, "Lote " + lote.Codigo);
        return lote;
    }

    public async Task<decimal> Disponible(Existencia existencia)
    {
        await LoteApto(existencia.LoteId);
        var cantidades = await db.Reservas.Where(x => x.ExistenciaId == existencia.Id && x.Estado == EstadoReserva.ACTIVA)
            .Select(x => x.Cantidad).ToListAsync();
        return existencia.CantidadFisica - cantidades.Sum();
    }

    public void Movimiento(Existencia existencia, decimal cantidad, string tipo, Guid referencia, string motivo = "")
    {
        existencia.CantidadFisica += cantidad;
        db.MovimientosStock.Add(new MovimientoStock
        {
            ExistenciaId = existencia.Id,
            Cantidad = cantidad,
            Tipo = tipo,
            ReferenciaId = referencia,
            ResponsableId = actor.Id,
            Fecha = DateTime.UtcNow,
            Motivo = motivo
        });
    }

    public Task<Guid> LoteExterno(LoteExternoPeticion p) => unidad.Ejecutar(async () =>
    {
        var producto = await db.Productos.FindAsync(p.ProductoId);
        if (producto is null || !producto.Activo)
            throw new ReglaException("PRODUCTO_NO_ACTIVO", "Selecciona un producto activo.").ConDetalle("ProductoId", p.ProductoId, producto is null ? "Producto seleccionado" : "Producto " + producto.Codigo + " · " + producto.Nombre);
        Validar.FechaReal(p.FechaProduccion);
        Validar.Previstas(p.FechaProduccion, p.Vencimiento);
        if (p.Vencimiento <= DateTime.UtcNow)
            throw new ReglaException("LOTE_VENCIDO", "No se puede recibir un lote vencido.").ConDetalle("Vencimiento", p.Vencimiento, producto is null ? "Producto seleccionado" : "Producto " + producto.Codigo + " · " + producto.Nombre);
        var lote = new Lote
        {
            Codigo = string.IsNullOrWhiteSpace(p.Codigo) ? await codigos.SiguienteAsync("LOT") : p.Codigo.Trim(),
            ProductoId = p.ProductoId,
            Procedencia = p.Procedencia.Trim(),
            ReferenciaExterna = p.Referencia.Trim(),
            Unidad = producto.UnidadVenta,
            FechaProduccion = p.FechaProduccion,
            Vencimiento = p.Vencimiento,
            Estado = EstadoLote.APTO
        };
        db.Lotes.Add(lote);
        auditoria.Registrar("LOTE_EXTERNO_DOCUMENTADO", "Lote", lote.Id);
        return lote.Id;
    });

    public Task<Guid> Pesar(PesajePeticion p) => unidad.Ejecutar(async () =>
    {
        var lote = await LoteApto(p.LoteId);
        var porUnidad = lote.Unidad == "unidad";
        // Un lote por unidad (por ejemplo cabezas de cerdo) se cuenta: la cantidad es entera y mayor que cero.
        if (porUnidad && (p.Cantidad is not decimal cantidad || cantidad <= 0 || cantidad > 999999999m || cantidad != decimal.Truncate(cantidad)))
            throw new ReglaException("PESAJE_CANTIDAD_INVALIDA",
                $"El lote {lote.Codigo} se cuenta por unidad: escribe una cantidad entera mayor que cero (por ejemplo 5, no 5,5).", 400,
                new { campo = "Cantidad", valor = p.Cantidad, motivo = "Debe ser entera" });
        if (porUnidad && (p.PesoBruto is not null || p.Tara is not null))
        {
            var producto = await db.Productos.Where(x => x.Id == lote.ProductoId).Select(x => x.Nombre).FirstOrDefaultAsync();
            throw new ReglaException("PESAJE_UNIDAD_SIN_PESO",
                $"El lote {lote.Codigo} de «{producto}» se cuenta por unidad: no lleva peso bruto ni tara, solo la cantidad.", 400,
                new { campo = p.PesoBruto is not null ? "PesoBruto" : "Tara", valor = p.PesoBruto ?? p.Tara, motivo = "No corresponde por unidad" });
        }
        // Por unidad la cantidad hace de bruto y la tara es cero; en kg o g se valida el peso como siempre.
        if (!porUnidad && p.Cantidad is not null)
            throw new ReglaException("PESAJE_CANTIDAD_NO_CORRESPONDE",
                $"El lote {lote.Codigo} se pesa en {lote.Unidad}: registra el peso bruto y la tara, no una cantidad.", 400,
                new { campo = "Cantidad", valor = p.Cantidad, motivo = "Solo para lotes por unidad" });
        var bruto = porUnidad ? p.Cantidad!.Value : p.PesoBruto ?? 0;
        var tara = porUnidad ? 0 : p.Tara ?? 0;
        if (!porUnidad && (bruto <= 0 || bruto > 999999999m || decimal.Round(bruto, 3) != bruto))
            throw new ReglaException("CANTIDAD_INVALIDA",
                $"El peso bruto del lote {lote.Codigo} debe ser mayor que cero, en {lote.Unidad} y con hasta tres decimales.", 400,
                new { campo = "PesoBruto", valor = p.PesoBruto, motivo = "Peso inválido" });
        if (tara < 0 || tara >= bruto || decimal.Round(tara, 3) != tara)
            throw new ReglaException("TARA_INVALIDA",
                $"La tara del lote {lote.Codigo} debe ser cero o positiva y menor que el peso bruto ({bruto:0.###} {lote.Unidad}).", 400,
                new { campo = "Tara", valor = p.Tara, motivo = "Mayor o igual al bruto" });
        if (lote.Unidad != p.Unidad)
            throw new ReglaException("UNIDAD_INCOMPATIBLE", "El pesaje debe usar la unidad del producto.");
        if (await db.Pesajes.AnyAsync(x => x.LoteId == lote.Id))
            throw new ReglaException("LOTE_YA_PESADO", "El lote ya tiene un pesaje confirmado.");
        // De un animal no puede salir más peso del que tenía al entrar: lo que falta es hueso y merma.
        // Se suma lo ya pesado de los lotes de su orden de faeneo (g se pasa a kg; los lotes por unidad no tienen peso).
        if (!porUnidad && lote.OrdenProduccionId is Guid ordenId)
        {
            var animal = await db.OrdenesProduccion.Where(o => o.Id == ordenId && o.AnimalId != null)
                .Join(db.Animales, o => o.AnimalId, a => a.Id, (o, a) => new { a.Identificacion, a.PesoIngreso })
                .FirstOrDefaultAsync();
            if (animal is not null)
            {
                var lotesDeLaOrden = db.Lotes.Vigentes().Where(l => l.OrdenProduccionId == ordenId).Select(l => l.Id);
                var anteriores = await db.Pesajes.Vigentes().Where(x => lotesDeLaOrden.Contains(x.LoteId))
                    .Select(x => new { x.Neto, x.Unidad }).ToListAsync();
                var yaPesado = anteriores.Sum(x => ServicioCamaras.EnKg(x.Neto, x.Unidad));
                var nuevo = ServicioCamaras.EnKg(bruto - tara, lote.Unidad);
                if (yaPesado + nuevo > animal.PesoIngreso)
                    throw new ReglaException("PESO_SUPERA_ANIMAL",
                        $"El animal {animal.Identificacion} entró con {ServicioCamaras.Kg(animal.PesoIngreso)} kg y de sus lotes ya se pesaron " +
                        $"{ServicioCamaras.Kg(yaPesado)} kg; con este pesaje ({ServicioCamaras.Kg(nuevo)} kg neto) se pasaría de su peso. " +
                        "Revisa el peso bruto y la tara.", 400,
                        new { campo = "PesoBruto", valor = p.PesoBruto, motivo = "Supera el peso de ingreso del animal" });
            }
        }
        var pesaje = new Pesaje
        {
            LoteId = lote.Id,
            ProductoId = lote.ProductoId,
            // Por unidad: bruto = neto = cantidad y tara cero. La entrada física suma ese neto sin cambios.
            PesoBruto = porUnidad ? p.Cantidad!.Value : bruto,
            Tara = porUnidad ? 0 : tara,
            Neto = porUnidad ? p.Cantidad!.Value : bruto - tara,
            Unidad = p.Unidad,
            Fecha = DateTime.UtcNow,
            ResponsableId = actor.Id,
            Observacion = (p.Observacion?.Trim() ?? "")
        };
        var resultado = await db.ResultadosProduccion.SingleOrDefaultAsync(x => x.LoteId == lote.Id);
        if (resultado is not null)
        {
            resultado.CantidadReal = pesaje.Neto;
            resultado.Estado = EstadoResultado.CONFIRMADO;
        }
        db.Pesajes.Add(pesaje);
        auditoria.Registrar("PESAJE_SIN_MOVIMIENTO_STOCK", "Pesaje", pesaje.Id);
        return pesaje.Id;
    });

    public Task<Guid> Entrada(EntradaPeticion p) => unidad.Ejecutar(async () =>
    {
        var peso = await db.Pesajes.FindAsync(p.PesajeId) ?? throw new ReglaException("NO_ENCONTRADO", "Pesaje no encontrado.", 404);
        Validar.NoEliminado(peso, "El pesaje", "pesajeId");
        await LoteApto(peso.LoteId);
        if (await db.EntradasInventario.AnyAsync(x => x.LoteId == peso.LoteId && x.ProductoId == peso.ProductoId))
            throw new ReglaException("ENTRADA_YA_REGISTRADA", "Este lote y producto ya tienen una entrada física.");
        var camara = await db.Camaras.FindAsync(p.CamaraId) ?? throw new ReglaException("CAMARA_NO_ENCONTRADA",
            "Elige una cámara de la lista para guardar el lote.", 404, new { campo = "camaraId", valor = p.CamaraId, motivo = "No existe" });
        Validar.NoEliminado(camara, $"La cámara {camara.Nombre}", "camaraId");
        if (!camara.Activa)
            throw new ReglaException("CAMARA_INACTIVA",
                $"«{camara.Nombre}» está desactivada y no recibe lotes. Elige otra cámara o actívala en Cámaras.", 409,
                new { campo = "camaraId", valor = camara.Codigo, motivo = "Inactiva" });
        // Los lotes por unidad no ocupan kg; los de g se pasan a kg.
        var kgEntrada = ServicioCamaras.EnKg(peso.Neto, peso.Unidad);
        if (kgEntrada > 0)
        {
            var libres = camara.CapacidadKg - await camaras.KgOcupados(camara.Id);
            if (kgEntrada > libres)
            {
                var sugeridas = await camaras.ConEspacio(kgEntrada, camara.Id);
                var sugerencia = sugeridas.Count == 0
                    ? " Ninguna otra cámara activa tiene ese espacio: libera espacio o amplía la capacidad."
                    : " Con espacio: " + string.Join(", ", sugeridas.Select(s => $"«{s.Nombre}» ({ServicioCamaras.Kg(s.KgLibres)} kg libres)")) + ".";
                throw new ReglaException("CAMARA_SIN_ESPACIO",
                    $"«{camara.Nombre}» tiene {ServicioCamaras.Kg(Math.Max(0, libres))} kg libres y la entrada es de {ServicioCamaras.Kg(kgEntrada)} kg. Elige otra cámara o libera espacio.{sugerencia}", 409,
                    new { campo = "camaraId", valor = camara.Codigo, motivo = "Sin espacio" });
            }
        }
        // El texto conserva el nombre de la cámara (y el estante, si se indicó) para el historial y las lecturas antiguas.
        var detalle = p.Ubicacion?.Trim() ?? "";
        var existencia = new Existencia
        {
            LoteId = peso.LoteId,
            ProductoId = peso.ProductoId,
            CamaraId = camara.Id,
            Ubicacion = detalle.Length == 0 ? camara.Nombre : camara.Nombre + " · " + detalle
        };
        var entrada = new EntradaInventario
        {
            PesajeId = peso.Id,
            LoteId = peso.LoteId,
            ProductoId = peso.ProductoId,
            ExistenciaId = existencia.Id,
            Cantidad = peso.Neto,
            ResponsableId = actor.Id,
            Fecha = DateTime.UtcNow
        };
        db.Existencias.Add(existencia);
        db.EntradasInventario.Add(entrada);
        Movimiento(existencia, peso.Neto, "ENTRADA", entrada.Id);
        auditoria.Registrar("ENTRADA_FISICA", "EntradaInventario", entrada.Id);
        await db.SaveChangesAsync();
        // Sprint 6: lo que entra se reserva solo para los pedidos que esperaban este producto.
        await ReservarPendientes(peso.ProductoId);
        return entrada.Id;
    });

    public Task<bool> AnularEntrada(Guid id, string motivo) => unidad.Ejecutar(async () =>
    {
        Validar.Motivo(motivo);
        var entrada = await db.EntradasInventario.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Entrada no encontrada.", 404).ConDetalle("Id", null, "Entrada seleccionada");
        if (entrada.Anulada)
            throw new ReglaException("ENTRADA_ANULADA", "La entrada ya fue anulada.").ConDetalle("Id", null, "Lote seleccionado");
        await Anular(entrada, motivo);
        return true;
    });

    /// <summary>Anula una entrada vigente: revierte su cantidad de la existencia si el stock no se usó.</summary>
    private async Task Anular(EntradaInventario entrada, string motivo)
    {
        var existencia = (await db.Existencias.FindAsync(entrada.ExistenciaId))!;
        if (existencia.CantidadFisica != entrada.Cantidad || await db.Reservas.AnyAsync(x => x.ExistenciaId == existencia.Id && x.Estado != EstadoReserva.LIBERADA))
            throw new ReglaException("ENTRADA_EN_USO", "No se puede anular stock consumido, despachado o reservado.").ConDetalle("Id", null, "Lote seleccionado");
        entrada.Anulada = true;
        entrada.AnuladaEn = DateTime.UtcNow;
        entrada.AnuladaPorId = actor.Id;
        entrada.MotivoAnulacion = motivo.Trim();
        Movimiento(existencia, -entrada.Cantidad, "ANULACION_ENTRADA", entrada.Id, motivo.Trim());
        auditoria.Registrar("ANULAR_ENTRADA", "EntradaInventario", entrada.Id);
    }

    public Task<Guid> Reservar(ReservaPeticion p) => unidad.Ejecutar(async () =>
    {
        Validar.Cantidad(p.Cantidad);
        var detalle = await db.DetallesPedido.Include(x => x.Pedido).SingleOrDefaultAsync(x => x.Id == p.DetallePedidoId)
            ?? throw new ReglaException("NO_ENCONTRADO", "Detalle no encontrado.", 404).ConDetalle("Id", null, "Detalle seleccionado");
        if (detalle.Pedido.EstadoComercial != EstadoComercial.CONFIRMADO || detalle.Estado == EstadoDetalle.CANCELADO)
            throw new ReglaException("PEDIDO_NO_VIGENTE", "El pedido no está confirmado.").ConDetalle("PedidoId", null, "Lote seleccionado");
        var existencia = await db.Existencias.FindAsync(p.ExistenciaId)
            ?? throw new ReglaException("SIN_EXISTENCIA_DISPONIBLE", "No hay existencia física para reservar.").ConDetalle("Cantidad", p.Cantidad, "Lote seleccionado");
        var reservado = await Reservado(detalle.Id);
        // Sprint 6: en productos por peso se admite hasta 5 % más de lo acordado (el peso real nunca es exacto).
        var maximo = ReglasNegocio.MaximoReservable(detalle.CantidadAcordada, detalle.Unidad);
        if (existencia.ProductoId != detalle.ProductoId || reservado + p.Cantidad > maximo)
            throw new ReglaException("RESERVA_INVALIDA", ReglasNegocio.PorPeso(detalle.Unidad)
                    ? $"El producto o la cantidad no corresponden al pedido: se puede reservar hasta {maximo:0.###} {detalle.Unidad} (lo acordado más 5 %)."
                    : "El producto o la cantidad no corresponden al pedido.")
                .ConDetalle("Cantidad", p.Cantidad, "Lote seleccionado");
        if (await Disponible(existencia) < p.Cantidad)
            throw new ReglaException("SIN_EXISTENCIA_DISPONIBLE", "Solo se reserva stock físico apto, descontando las reservas.").ConDetalle("Cantidad", p.Cantidad, "Lote seleccionado");
        var reserva = await AgregarReserva(detalle, existencia.Id, p.Cantidad);
        auditoria.Registrar("RESERVAR", "Reserva", reserva.Id);
        await CerrarLinea(detalle, reservado + p.Cantidad, lanzar: true);
        return reserva.Id;
    });

    /// <summary>Sprint 6 · Reserva automática: aparta para cada línea pendiente del pedido el stock físico apto que haya,
    /// empezando por el lote que vence primero. Lo que falta queda «por producir» y se reserva solo cuando entra stock.</summary>
    public async Task<List<LineaReservada>> ReservarPedido(Guid pedidoId)
    {
        var detalles = await db.DetallesPedido.Include(x => x.Pedido).Include(x => x.Producto)
            .Where(x => x.PedidoId == pedidoId && x.Estado != EstadoDetalle.CANCELADO).ToListAsync();
        var lineas = new List<LineaReservada>();
        foreach (var detalle in detalles.OrderBy(x => x.Producto.Nombre).ThenBy(x => x.Id))
            lineas.Add(await ReservarLinea(detalle));
        return lineas;
    }

    /// <summary>Sprint 6 · Cuando entra stock de un producto, se reserva solo para los pedidos que lo esperan, del que se
    /// comprometió primero al último. Solo alcanza pedidos confirmados que todavía no salieron.</summary>
    public async Task<List<LineaReservada>> ReservarPendientes(Guid productoId)
    {
        var detalles = await db.DetallesPedido.Include(x => x.Pedido).Include(x => x.Producto)
            .Where(x => x.ProductoId == productoId && x.Estado == EstadoDetalle.PENDIENTE
                && x.Pedido.EstadoComercial == EstadoComercial.CONFIRMADO && x.Pedido.EliminadoEn == null
                && !db.Entregas.Any(e => e.PedidoId == x.PedidoId && e.Estado != EstadoEntrega.CANCELADA))
            .ToListAsync();
        var lineas = new List<LineaReservada>();
        foreach (var detalle in detalles.OrderBy(x => x.Pedido.FechaComprometida).ThenBy(x => x.Pedido.Fecha).ThenBy(x => x.Id))
        {
            var linea = await ReservarLinea(detalle);
            if (linea.ReservadoAhora > 0)
                lineas.Add(linea);
        }
        return lineas;
    }

    /// <summary>Sprint 6 · «Reservar lo disponible»: reparte el stock libre (por ejemplo, el que soltó un pedido cancelado o
    /// ajustado) entre los pedidos que esperan, del más urgente al menos urgente.</summary>
    public Task<List<LineaReservada>> ReservarDisponible() => unidad.Ejecutar(async () =>
    {
        var productos = await db.DetallesPedido.Where(x => x.Estado == EstadoDetalle.PENDIENTE && x.Pedido.EstadoComercial == EstadoComercial.CONFIRMADO
                && x.Pedido.EliminadoEn == null && !db.Entregas.Any(e => e.PedidoId == x.PedidoId && e.Estado != EstadoEntrega.CANCELADA))
            .Select(x => x.ProductoId).Distinct().ToListAsync();
        var lineas = new List<LineaReservada>();
        foreach (var producto in productos)
            lineas.AddRange(await ReservarPendientes(producto));
        if (lineas.Count > 0)
            auditoria.Registrar("RESERVAR_DISPONIBLE", "Reserva", Guid.Empty);
        return lineas;
    });

    private async Task<LineaReservada> ReservarLinea(DetallePedido detalle)
    {
        var reservado = await Reservado(detalle.Id);
        var falta = detalle.CantidadConfirmada - reservado;
        decimal ahora = 0;
        if (falta > 0)
        {
            var momento = DateTime.UtcNow;
            var candidatas = await (from e in db.Existencias
                                    join l in db.Lotes on e.LoteId equals l.Id
                                    where e.ProductoId == detalle.ProductoId && l.EliminadoEn == null && l.Estado == EstadoLote.APTO && l.Vencimiento > momento
                                    orderby l.Vencimiento, l.FechaProduccion, l.Codigo
                                    select e).ToListAsync();
            foreach (var existencia in candidatas.Where(x => x.CantidadFisica > 0))
            {
                if (falta <= 0)
                    break;
                var reservadas = await db.Reservas.Where(x => x.ExistenciaId == existencia.Id && x.Estado == EstadoReserva.ACTIVA)
                    .Select(x => x.Cantidad).ToListAsync();
                var cantidad = Math.Min(existencia.CantidadFisica - reservadas.Sum(), falta);
                if (cantidad <= 0)
                    continue;
                var reserva = await AgregarReserva(detalle, existencia.Id, cantidad);
                auditoria.Registrar("RESERVA_AUTOMATICA", "Reserva", reserva.Id);
                falta -= cantidad;
                ahora += cantidad;
                reservado += cantidad;
            }
        }
        var ajustado = await CerrarLinea(detalle, reservado, lanzar: false);
        return new LineaReservada(detalle.Id, detalle.PedidoId, detalle.Pedido.Codigo, detalle.ProductoId, detalle.Producto.Nombre,
            detalle.Unidad, detalle.CantidadConfirmada, reservado, Math.Max(0, detalle.CantidadConfirmada - reservado), ahora, ajustado);
    }

    /// <summary>Sprint 6 · Ajuste acordado con el cliente: libera lo reservado de la línea, la deja en su nueva cantidad (0 la
    /// cancela) y vuelve a reservar lo que haga falta, desde el lote que vence primero.</summary>
    public async Task<LineaReservada?> AjustarLinea(DetallePedido detalle, decimal cantidad, string motivo)
    {
        foreach (var r in await db.Reservas.Where(x => x.DetallePedidoId == detalle.Id && x.Estado == EstadoReserva.ACTIVA).ToListAsync())
        {
            r.Estado = EstadoReserva.LIBERADA;
            r.MotivoLiberacion = "Ajuste del pedido: " + motivo;
            auditoria.Registrar("LIBERAR", "Reserva", r.Id);
        }
        await db.SaveChangesAsync();
        detalle.CantidadAcordada = cantidad;
        detalle.CantidadConfirmada = cantidad;
        if (cantidad == 0)
        {
            detalle.Estado = EstadoDetalle.CANCELADO;
            return null;
        }
        detalle.Estado = EstadoDetalle.PENDIENTE;
        return await ReservarLinea(detalle);
    }

    /// <summary>Suma a la reserva activa de la línea en esa existencia, o crea una (solo puede haber una activa por par).</summary>
    private async Task<Reserva> AgregarReserva(DetallePedido detalle, Guid existenciaId, decimal cantidad)
    {
        var reserva = await db.Reservas.SingleOrDefaultAsync(x => x.DetallePedidoId == detalle.Id && x.ExistenciaId == existenciaId && x.Estado == EstadoReserva.ACTIVA);
        if (reserva is null)
        {
            reserva = new Reserva
            {
                DetallePedidoId = detalle.Id,
                ExistenciaId = existenciaId,
                Cantidad = cantidad,
                Estado = EstadoReserva.ACTIVA,
                Fecha = DateTime.UtcNow,
                ResponsableId = actor.Id
            };
            db.Reservas.Add(reserva);
        }
        else
            reserva.Cantidad += cantidad;
        await db.SaveChangesAsync();
        return reserva;
    }

    private async Task<decimal> Reservado(Guid detalleId) =>
        (await db.Reservas.Where(x => x.DetallePedidoId == detalleId && x.Estado == EstadoReserva.ACTIVA).Select(x => x.Cantidad).ToListAsync()).Sum();

    /// <summary>Marca la línea como reservada cuando lo reservado la cubre. En productos por peso, si lo reservado está dentro del
    /// ±5 % de lo acordado y no coincide con lo que se cobra, la línea pasa al peso real: cambia la cantidad y el cargo.
    /// Devuelve si se ajustó el peso.</summary>
    private async Task<bool> CerrarLinea(DetallePedido detalle, decimal reservado, bool lanzar)
    {
        var ajustado = false;
        if (ReglasNegocio.PorPeso(detalle.Unidad) && reservado > 0 && reservado != detalle.CantidadConfirmada
            && reservado >= ReglasNegocio.MinimoCompleto(detalle.CantidadAcordada, detalle.Unidad)
            && reservado <= ReglasNegocio.MaximoReservable(detalle.CantidadAcordada, detalle.Unidad))
            ajustado = await AjustarPesoReal(detalle, reservado, lanzar);
        if (detalle.Estado is EstadoDetalle.PENDIENTE or EstadoDetalle.RESERVADO)
            detalle.Estado = reservado >= detalle.CantidadConfirmada ? EstadoDetalle.RESERVADO : EstadoDetalle.PENDIENTE;
        return ajustado;
    }

    /// <summary>Sprint 6 · Tolerancia de peso: la línea se cobra por el peso real reservado. Si el cargo ya tiene pagos por más
    /// de lo que quedaría, no se ajusta (con <paramref name="lanzar"/> se avisa).</summary>
    private async Task<bool> AjustarPesoReal(DetallePedido detalle, decimal real, bool lanzar)
    {
        var importe = Consultas.Dinero(real * detalle.PrecioAcordado);
        var cargo = await db.Cargos.SingleOrDefaultAsync(x => x.DetallePedidoId == detalle.Id && !x.Anulado && x.Tipo == TipoCargo.PRODUCTO);
        if (cargo is not null)
        {
            var aplicado = (await (from a in db.AplicacionesPago
                                   join pago in db.Pagos on a.PagoId equals pago.Id
                                   where a.CargoId == cargo.Id && !pago.Anulado
                                   select a.Importe).ToListAsync()).Sum();
            if (aplicado > importe)
            {
                if (lanzar)
                    throw new ReglaException("PESO_MENOR_QUE_LO_PAGADO",
                        $"Con el peso real ({real:0.###} {detalle.Unidad}) la línea cuesta Bs {importe:0.00}, pero ya tiene pagos por Bs {aplicado:0.00}. Reserva más o anula ese pago.")
                        .ConDetalle("Cantidad", real, "Pedido " + detalle.Pedido.Codigo);
                return false;
            }
            cargo.Importe = importe;
        }
        var anterior = detalle.CantidadConfirmada;
        detalle.CantidadConfirmada = real;
        var pedido = await db.Pedidos.Include(x => x.Detalles).SingleAsync(x => x.Id == detalle.PedidoId);
        pedido.CostoEstimadoConfirmado = Consultas.Dinero(pedido.Detalles.Sum(d => d.CantidadConfirmada * d.CostoReferenciaAcordado));
        pedido.MargenEstimadoConfirmado = Consultas.Dinero(pedido.Detalles.Sum(d => d.CantidadConfirmada * (d.PrecioAcordado - d.CostoReferenciaAcordado)));
        auditoria.Registrar($"AJUSTE_PESO_REAL {anterior:0.###} -> {real:0.###} {detalle.Unidad}", "DetallePedido", detalle.Id);
        await fidelidad.Recalcular(detalle.PedidoId);
        await promociones.Recalcular(detalle.PedidoId);
        return true;
    }

    public Task<bool> Liberar(Guid id, string motivo) => unidad.Ejecutar(async () =>
    {
        Validar.Motivo(motivo);
        var r = await db.Reservas.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Reserva no encontrada.", 404).ConDetalle("Id", null, "Reserva seleccionada");
        if (r.Estado != EstadoReserva.ACTIVA)
            throw new ReglaException("RESERVA_NO_ACTIVA", "Solo se libera una reserva activa.").ConDetalle("Id", null, "Lote seleccionado");
        await Liberar(r, motivo);
        return true;
    });

    /// <summary>Libera una reserva activa: su pedido vuelve a quedar pendiente de preparación.</summary>
    private async Task Liberar(Reserva r, string motivo)
    {
        r.Estado = EstadoReserva.LIBERADA;
        r.MotivoLiberacion = motivo.Trim();
        var detalle = (await db.DetallesPedido.FindAsync(r.DetallePedidoId))!;
        detalle.Estado = EstadoDetalle.PENDIENTE;
        var pedido = (await db.Pedidos.FindAsync(detalle.PedidoId))!;
        pedido.EstadoPreparacion = EstadoPreparacion.PENDIENTE;
        auditoria.Registrar("LIBERAR", "Reserva", r.Id);
    }

    /// <summary>Bloquea el lote (en revisión), libera sus reservas, abre su incidencia y alcanza a los derivados que lo consumieron.</summary>
    /// <param name="id">Lote que se bloquea.</param>
    /// <param name="motivo">Texto de la incidencia.</param>
    /// <param name="visitados">Lotes ya recorridos en la cascada.</param>
    /// <param name="desde">Si se conoce cuándo empezó el problema, solo los consumos posteriores contaminan a los derivados;
    /// sin fecha, por precaución, se bloquea todo derivado que consumió del lote.</param>
    public async Task BloquearLote(Guid id, string motivo, HashSet<Guid>? visitados = null, DateTime? desde = null)
    {
        visitados ??= [];
        if (!visitados.Add(id))
            return;
        var lote = await db.Lotes.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Lote no encontrado.", 404).ConDetalle("LoteId", null, "Lote seleccionado");
        lote.Estado = EstadoLote.BLOQUEADO;
        var resultado = await db.ResultadosProduccion.SingleOrDefaultAsync(x => x.LoteId == id);
        if (resultado is not null)
            resultado.Estado = EstadoResultado.BLOQUEADO;
        db.Incidencias.Add(new Incidencia { LoteId = id, Motivo = motivo, Fecha = DateTime.UtcNow, ResponsableId = actor.Id });
        var existencias = db.Existencias.Where(x => x.LoteId == id).Select(x => x.Id);
        var reservas = await db.Reservas.Where(x => existencias.Contains(x.ExistenciaId) && x.Estado == EstadoReserva.ACTIVA).ToListAsync();
        foreach (var reserva in reservas)
        {
            reserva.Estado = EstadoReserva.LIBERADA;
            reserva.MotivoLiberacion = "Bloqueo sanitario o de calidad del lote";
            var detalle = (await db.DetallesPedido.FindAsync(reserva.DetallePedidoId))!;
            detalle.Estado = EstadoDetalle.PENDIENTE;
            var pedido = (await db.Pedidos.FindAsync(detalle.PedidoId))!;
            pedido.EstadoPreparacion = EstadoPreparacion.BLOQUEADO;
        }
        var ordenes = await db.InsumosProduccion.Where(x => existencias.Contains(x.ExistenciaId) && (desde == null || x.Fecha >= desde))
            .Select(x => x.OrdenProduccionId).Distinct().ToListAsync();
        foreach (var ordenId in ordenes)
        {
            var orden = (await db.OrdenesProduccion.FindAsync(ordenId))!;
            if (orden.Estado is not (EstadoOrdenProduccion.CONFIRMADA or EstadoOrdenProduccion.ANULADA))
                orden.Estado = EstadoOrdenProduccion.BLOQUEADA;
            foreach (var hijo in await db.Lotes.Where(x => x.OrdenProduccionId == ordenId).Select(x => x.Id).ToListAsync())
                await BloquearLote(hijo, "Insumo rechazado: " + lote.Codigo, visitados);
        }
        auditoria.Registrar("BLOQUEAR_SIN_REVERTIR_CONSUMO", "Lote", id);
    }

    public Task<bool> RechazarLote(Guid id, string motivo) => unidad.Ejecutar(async () =>
    {
        Validar.Motivo(motivo);
        await BloquearLote(id, motivo.Trim());
        return true;
    });

    public Task<bool> ResolverIncidencia(Guid id, string motivo) => unidad.Ejecutar(async () =>
    {
        Validar.Motivo(motivo);
        var incidencia = await db.Incidencias.FindAsync(id)
            ?? throw new ReglaException("NO_ENCONTRADO", "Incidencia no encontrada.", 404).ConDetalle("Id", null, "Incidencia seleccionada");
        if (incidencia.Resuelta)
            throw new ReglaException("INCIDENCIA_YA_RESUELTA", "La incidencia ya está resuelta.", 400).ConDetalle("Motivo", null, "Lote seleccionado");
        incidencia.Resuelta = true;
        incidencia.Resolucion = motivo.Trim();
        incidencia.ResueltaEn = DateTime.UtcNow;
        auditoria.Registrar("RESOLVER", "Incidencia", id);
        return true;
    });

    public Task<Guid> Frio(FrioPeticion p) => unidad.Ejecutar(async () =>
    {
        Validar.FechaReal(p.Fecha);
        if (p.InicioFalla is DateTime inicio)
        {
            Validar.FechaReal(inicio);
            if (inicio > p.Fecha)
                throw new ReglaException("INICIO_FALLA_INVALIDO", "El inicio de la falla debe ser anterior o igual a la hora de la lectura.", 400);
        }
        var camara = p.LoteId is null && p.EntregaId is null;
        if (camara && !actor.Tiene("inventario.administrar"))
            throw new ReglaException("SIN_PERMISO", "El control de una cámara completa requiere permiso de inventario.", 403);
        if (camara && p.Evaluacion == EvaluacionFrio.RECHAZADO && p.InicioFalla is null)
            throw new ReglaException("INICIO_FALLA_REQUERIDO", "Para rechazar una cámara indica desde qué hora estuvo fuera de temperatura (tras revisar su registro).", 400);
        if (p.Temperatura < -100 || p.Temperatura > 100 || decimal.Round(p.Temperatura, 2) != p.Temperatura)
            throw new ReglaException("TEMPERATURA_INVALIDA", "Registra una temperatura en °C entre -100 y 100, con hasta dos decimales.", 400);
        if (p.LoteId is not null && !actor.Tiene("inventario.administrar"))
            throw new ReglaException("SIN_PERMISO", "El control de lotes en almacén requiere permiso de inventario.", 403);
        if (p.LoteId is not null && p.EntregaId is not null)
            throw new ReglaException("REFERENCIA_FRIO_INVALIDA", "Indica un lote, una entrega o solo la cámara, no varios a la vez.", 400);
        if (p.EntregaId is not null)
        {
            var entrega = await db.Entregas.FindAsync(p.EntregaId) ?? throw new ReglaException("NO_ENCONTRADO", "Entrega no encontrada.", 404);
            if (entrega.ResponsableId != actor.Id && !actor.GestionGlobal && !actor.Principal.IsInRole("ADMINISTRADOR"))
                throw new ReglaException("SIN_PERMISO", "La entrega no está asignada a tu cuenta.", 403);
        }
        Camara? camaraElegida = null;
        if (p.CamaraId is Guid camaraId)
        {
            camaraElegida = await db.Camaras.FindAsync(camaraId) ?? throw new ReglaException("CAMARA_NO_ENCONTRADA",
                "Elige una cámara de la lista.", 404, new { campo = "camaraId", valor = camaraId, motivo = "No existe" });
            Validar.NoEliminado(camaraElegida, $"La cámara {camaraElegida.Nombre}", "camaraId");
        }
        else if (string.IsNullOrWhiteSpace(p.Ubicacion))
            throw new ReglaException("UBICACION_REQUERIDA", "Elige la cámara o el lugar donde se tomó la lectura.", 400,
                new { campo = "camaraId", valor = (object?)null, motivo = "Obligatoria" });
        if (p.LoteId is not null)
        {
            var lote = await db.Lotes.FindAsync(p.LoteId) ?? throw new ReglaException("NO_ENCONTRADO", "Lote no encontrado.", 404);
            Validar.NoEliminado(lote, $"El lote {lote.Codigo}", "loteId");
        }
        var control = new ControlFrio
        {
            LoteId = p.LoteId,
            EntregaId = p.EntregaId,
            Temperatura = p.Temperatura,
            Evaluacion = p.Evaluacion,
            Ubicacion = string.IsNullOrWhiteSpace(p.Ubicacion) ? camaraElegida!.Nombre : p.Ubicacion.Trim(),
            CamaraId = camaraElegida?.Id,
            Observacion = (p.Observacion?.Trim() ?? ""),
            Fecha = p.Fecha,
            InicioFalla = p.InicioFalla,
            ResponsableId = actor.Id
        };
        db.ControlesFrio.Add(control);
        if (p.Evaluacion == EvaluacionFrio.RECHAZADO)
        {
            if (camara)
                await BloquearCamara(control.Ubicacion, control.CamaraId, p.InicioFalla!.Value, p.Fecha, control.Observacion);
            else if (p.LoteId is Guid loteId)
                await BloquearLote(loteId, (p.Observacion?.Trim() ?? ""), null, p.InicioFalla);
            else
            {
                var entrega = (await db.Entregas.FindAsync(p.EntregaId))!;
                var existencias = await (from r in db.Reservas
                                         join d in db.DetallesPedido on r.DetallePedidoId equals d.Id
                                         join e in db.Existencias on r.ExistenciaId equals e.Id
                                         where d.PedidoId == entrega.PedidoId && r.Estado != EstadoReserva.LIBERADA
                                         select e.LoteId).Distinct().ToListAsync();
                foreach (var lote in existencias)
                    await BloquearLote(lote, (p.Observacion?.Trim() ?? ""), null, p.InicioFalla);
                entrega.Version++;
            }
        }
        auditoria.Registrar("REGISTRAR_CONTROL_FRIO", "ControlFrio", control.Id);
        return control.Id;
    });

    /// <summary>
    /// Lote: sin pesaje, existencias ni otros registros que lo nombren se borra de la base. Si ya tuvo existencia, solo se
    /// elimina cuando está en cero y sin reservas activas, y va a la papelera con su trazabilidad. Con stock: LOTE_CON_STOCK.
    /// </summary>
    public Task<EliminacionRespuesta> EliminarLote(Guid id, string? motivo) => unidad.Ejecutar(async () =>
    {
        var lote = await db.Lotes.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Lote no encontrado.", 404);
        var existencias = db.Existencias.Where(x => x.LoteId == id);
        var stock = (await existencias.Select(x => x.CantidadFisica).ToListAsync()).Sum();
        var reservado = await db.Reservas.AnyAsync(r => existencias.Any(e => e.Id == r.ExistenciaId) && r.Estado == EstadoReserva.ACTIVA);
        if (stock > 0 || reservado)
            throw new ReglaException("LOTE_CON_STOCK",
                $"El lote {lote.Codigo} todavía tiene {stock:0.###} {lote.Unidad} en almacén. Despáchalos, consúmelos o anula su entrada antes de eliminarlo.",
                409, new { campo = "id", valor = lote.Codigo, motivo = $"{stock:0.###} {lote.Unidad} en existencia" });
        var vinculos = ServicioEliminacion.Vinculos(
            (await db.Pesajes.AnyAsync(x => x.LoteId == id), "pesajes"),
            (await existencias.AnyAsync(), "existencias"),
            (await db.ResultadosProduccion.AnyAsync(x => x.LoteId == id), "orden de producción"),
            (await db.Incidencias.AnyAsync(x => x.LoteId == id), "incidencias"),
            (await db.ControlesFrio.AnyAsync(x => x.LoteId == id), "controles de frío"));
        return eliminacion.Eliminar(lote, "Lote", id, motivo, vinculos);
    });

    /// <summary>
    /// Pesaje: sin entrada de inventario se borra y el lote vuelve a quedar pendiente de pesaje (se puede pesar otra vez).
    /// Si su entrada fue anulada, va a la papelera. Con la entrada vigente no se elimina: PESAJE_CON_ENTRADA (anularla primero).
    /// </summary>
    public Task<EliminacionRespuesta> EliminarPesaje(Guid id, string? motivo) => unidad.Ejecutar(async () =>
    {
        var pesaje = await db.Pesajes.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Pesaje no encontrado.", 404);
        var lote = (await db.Lotes.FindAsync(pesaje.LoteId))!;
        var entradas = await db.EntradasInventario.Where(x => x.PesajeId == id).ToListAsync();
        if (entradas.Any(x => !x.Anulada))
            throw new ReglaException("PESAJE_CON_ENTRADA",
                $"El pesaje de {pesaje.Neto:0.###} {pesaje.Unidad} del lote {lote.Codigo} ya entró al almacén. Anula primero su entrada de inventario.",
                409, new { campo = "id", valor = lote.Codigo, motivo = "Entrada vigente" });
        var vinculos = ServicioEliminacion.Vinculos((entradas.Count > 0, "entrada de inventario anulada"));
        if (vinculos.Length == 0)
        {
            var resultado = await db.ResultadosProduccion.SingleOrDefaultAsync(x => x.LoteId == lote.Id);
            if (resultado is not null && resultado.Estado == EstadoResultado.CONFIRMADO)
            {
                resultado.CantidadReal = null;
                resultado.Estado = EstadoResultado.PENDIENTE_PESAJE;
            }
        }
        return eliminacion.Eliminar(pesaje, "Pesaje", id, motivo, vinculos);
    });

    /// <summary>
    /// Entrada de inventario: nunca se borra de la base, porque su movimiento de stock la nombra. Si está vigente se anula
    /// primero con el mismo motivo (las reglas de siempre: ENTRADA_EN_USO si su stock ya se reservó, consumió o despachó)
    /// y después va a la papelera.
    /// </summary>
    public Task<EliminacionRespuesta> EliminarEntrada(Guid id, string? motivo) => unidad.Ejecutar(async () =>
    {
        var entrada = await db.EntradasInventario.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Entrada no encontrada.", 404);
        var texto = ServicioEliminacion.Motivo(motivo);
        if (entrada.EliminadoEn is null && !entrada.Anulada)
            await Anular(entrada, texto);
        return eliminacion.Eliminar(entrada, "EntradaInventario", id, texto, ["movimientos de stock"]);
    });

    /// <summary>
    /// Reserva: nunca se borra de la base, porque el pedido la nombra. Una reserva activa se libera primero con el mismo
    /// motivo y después va a la papelera; una liberada va directo. Una reserva ya despachada no se elimina: RESERVA_DESPACHADA.
    /// </summary>
    public Task<EliminacionRespuesta> EliminarReserva(Guid id, string? motivo) => unidad.Ejecutar(async () =>
    {
        var reserva = await db.Reservas.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Reserva no encontrada.", 404);
        var texto = ServicioEliminacion.Motivo(motivo);
        if (reserva.Estado == EstadoReserva.CONSUMIDA)
        {
            var pedido = await (from d in db.DetallesPedido join p in db.Pedidos on d.PedidoId equals p.Id
                                where d.Id == reserva.DetallePedidoId select p.Codigo).SingleAsync();
            throw new ReglaException("RESERVA_DESPACHADA",
                $"La reserva de {reserva.Cantidad:0.###} del pedido {pedido} ya salió en un despacho y forma parte de su entrega. No se elimina.",
                409, new { campo = "id", valor = pedido, motivo = "Despachada" });
        }
        if (reserva.EliminadoEn is null && reserva.Estado == EstadoReserva.ACTIVA)
            await Liberar(reserva, texto);
        return eliminacion.Eliminar(reserva, "Reserva", id, texto, ["pedido"]);
    });

    /// <summary>
    /// Control de frío: un control APTO u OBSERVADO no bloqueó nada y se borra de la base. Un RECHAZADO bloqueó lotes y abrió
    /// incidencias, así que va a la papelera; los lotes siguen bloqueados hasta que se revisen por su cuenta.
    /// </summary>
    public Task<EliminacionRespuesta> EliminarControlFrio(Guid id, string? motivo) => unidad.Ejecutar(async () =>
    {
        var control = await db.ControlesFrio.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Control de frío no encontrado.", 404);
        var vinculos = ServicioEliminacion.Vinculos((control.Evaluacion == EvaluacionFrio.RECHAZADO, "lotes bloqueados"));
        return eliminacion.Eliminar(control, "ControlFrio", id, motivo, vinculos);
    });

    /// <summary>
    /// Incidencia: nunca se borra de la base, porque es la explicación de un bloqueo. Una resuelta va a la papelera; una
    /// abierta no se elimina: INCIDENCIA_ABIERTA (resolverla primero, con lo que se decidió).
    /// </summary>
    public Task<EliminacionRespuesta> EliminarIncidencia(Guid id, string? motivo) => unidad.Ejecutar(async () =>
    {
        var incidencia = await db.Incidencias.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Incidencia no encontrada.", 404);
        if (!incidencia.Resuelta)
            throw new ReglaException("INCIDENCIA_ABIERTA",
                $"La incidencia «{(incidencia.Motivo.Length > 80 ? incidencia.Motivo[..80] + "…" : incidencia.Motivo)}» sigue abierta. Resuélvela primero indicando qué se decidió.",
                409, new { campo = "id", valor = id, motivo = "Abierta" });
        var vinculos = ServicioEliminacion.Vinculos((incidencia.LoteId is not null, "lote"), (incidencia.AnimalId is not null, "animal"));
        return eliminacion.Eliminar(incidencia, "Incidencia", id, motivo, vinculos.Length == 0 ? ["historial"] : vinculos);
    });

    private static string Bolivia(DateTime utc) => utc.AddHours(-4).ToString("dd/MM/yyyy HH:mm");

    /// <summary>Falla de una cámara: entra en revisión (bloqueado) todo lote que estuvo en ella desde el inicio de la falla hasta
    /// la lectura: el que seguía con stock y el que tuvo movimientos después del inicio. Lo que salió antes queda libre.
    /// Los derivados se bloquean solo si consumieron después del inicio. La incidencia deja anotado lo despachado en ese lapso.</summary>
    // Con cámara elegida se filtra por CamaraId: solo se bloquean los lotes de esa cámara. Las lecturas antiguas, sin
    // cámara, conservan el filtro por el texto de la ubicación.
    private async Task BloquearCamara(string ubicacion, Guid? camaraId, DateTime inicio, DateTime lectura, string observacion)
    {
        var candidatas = await db.Existencias.Where(e => camaraId != null ? e.CamaraId == camaraId : e.Ubicacion == ubicacion)
            .Select(e => new
            {
                e.Id,
                e.LoteId,
                e.CantidadFisica,
                Ingreso = db.MovimientosStock.Where(m => m.ExistenciaId == e.Id && m.Tipo == "ENTRADA").Min(m => (DateTime?)m.Fecha),
                MovioDespues = db.MovimientosStock.Any(m => m.ExistenciaId == e.Id && m.Fecha >= inicio),
                Despachado = db.MovimientosStock.Where(m => m.ExistenciaId == e.Id && m.Tipo == "DESPACHO" && m.Fecha >= inicio)
                    .Sum(m => (decimal?)-m.Cantidad) ?? 0
            }).ToListAsync();
        var visitados = new HashSet<Guid>();
        // La lectura se anota al minuto (HH:mm): lo que entró dentro de ese mismo minuto también estuvo expuesto.
        var limite = new DateTime(lectura.Ticks - lectura.Ticks % TimeSpan.TicksPerMinute, lectura.Kind).AddMinutes(1);
        foreach (var grupo in candidatas.Where(x => x.Ingreso != null && x.Ingreso < limite && (x.CantidadFisica > 0 || x.MovioDespues))
                     .GroupBy(x => x.LoteId))
        {
            var lote = await db.Lotes.FindAsync(grupo.Key);
            if (lote is null || lote.Estado == EstadoLote.BLOQUEADO)
                continue;
            var despachado = grupo.Sum(x => x.Despachado);
            var motivo = $"Falla de frío en {ubicacion} desde {Bolivia(inicio)} (lectura {Bolivia(lectura)}): {observacion}"
                + (despachado > 0 ? $" Atención: después del inicio de la falla se despacharon {despachado:0.###} {lote.Unidad} de este lote." : "");
            await BloquearLote(lote.Id, motivo.Length > 1000 ? motivo[..1000] : motivo, visitados, inicio);
        }
    }
}
