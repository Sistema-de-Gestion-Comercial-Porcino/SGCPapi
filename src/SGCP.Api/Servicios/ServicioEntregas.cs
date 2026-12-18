using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Contratos.Respuestas;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Entidades;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Seguridad;

namespace SGCP.Api.Servicios;

public record ResultadoSincronizacion(Guid ClaveUnica, Guid RecepcionId, EstadoRecepcion Estado, bool Duplicada, DateTime FechaSincronizacion);

public class ServicioEntregas(SgcpContext db, UnidadTrabajo unidad, ActorActual actor,
    ServicioAuditoria auditoria, ServicioFinanzas finanzas, ServicioInventario inventario, GeneradorCodigo codigos,
    ServicioEliminacion eliminacion, ServicioNotasVenta notas)
{
    public Task<Guid> Transporte(Guid? id, TransportePeticion p) => unidad.Ejecutar(async () =>
    {
        var t = id is null ? new Transporte { Activo = true } : await db.Transportes.FindAsync(id)
            ?? throw new ReglaException("NO_ENCONTRADO", "Transporte no encontrado.", 404).ConDetalle("Id", null, "Transporte seleccionado");
        if (id is not null && await db.Rutas.AnyAsync(x => x.TransporteId == id && x.Estado == EstadoRuta.EN_REPARTO))
            throw new ReglaException("TRANSPORTE_EN_USO", "No se cambia un transporte en reparto.").ConDetalle("Activo", null, "Transporte " + t.Codigo);
        t.Codigo = p.Codigo.Trim();
        t.Modalidad = p.Modalidad;
        t.Transportista = p.Transportista.Trim();
        t.Contacto = p.Contacto.Trim();
        t.Placa = p.Placa.Trim();
        t.DescripcionVehiculo = p.DescripcionVehiculo.Trim();
        t.Conservacion = p.Conservacion.Trim();
        if (id is null)
            db.Transportes.Add(t);
        auditoria.Registrar("GUARDAR_TRANSPORTE", "Transporte", t.Id);
        return t.Id;
    });

    public Task<bool> EstadoTransporte(Guid id, bool activo) => unidad.Ejecutar(async () =>
    {
        var t = await db.Transportes.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Transporte no encontrado.", 404).ConDetalle("Id", null, "Transporte seleccionado");
        if (!activo && await db.Rutas.AnyAsync(x => x.TransporteId == id && x.Estado != EstadoRuta.FINALIZADA))
            throw new ReglaException("TRANSPORTE_EN_USO", "El transporte tiene rutas pendientes.").ConDetalle("Activo", null, "Transporte " + t.Codigo);
        if (activo)
            Validar.NoEliminado(t, $"El transporte {t.Codigo}", "id");
        t.Activo = activo;
        auditoria.Registrar("ESTADO_TRANSPORTE", "Transporte", id);
        return true;
    });

    /// <summary>
    /// Transporte: se borra si nunca tuvo rutas; con rutas va a la papelera e inactivo. No se elimina mientras está en una
    /// ruta EN_REPARTO.
    /// </summary>
    public Task<EliminacionRespuesta> EliminarTransporte(Guid id, string? motivo) => unidad.Ejecutar(async () =>
    {
        var t = await db.Transportes.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Transporte no encontrado.", 404);
        var enReparto = await db.Rutas.Where(x => x.TransporteId == id && x.Estado == EstadoRuta.EN_REPARTO).Select(x => x.Codigo).FirstOrDefaultAsync();
        if (enReparto is not null)
            throw new ReglaException("TRANSPORTE_EN_REPARTO",
                $"El transporte {t.Codigo} ({t.Placa}) está en la ruta {enReparto}, que sigue en reparto. Finaliza la ruta antes de eliminarlo.",
                409, new { campo = "id", valor = t.Codigo, motivo = "En reparto" });
        var vinculos = ServicioEliminacion.Vinculos((await db.Rutas.AnyAsync(x => x.TransporteId == id), "rutas"));
        t.Activo = false;
        return eliminacion.Eliminar(t, "Transporte", id, motivo, vinculos);
    });

    /// <summary>Ruta: se borra si no tiene entregas; con entregas va a la papelera. No se elimina mientras está EN_REPARTO.</summary>
    public Task<EliminacionRespuesta> EliminarRuta(Guid id, string? motivo) => unidad.Ejecutar(async () =>
    {
        var r = await db.Rutas.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Ruta no encontrada.", 404);
        if (r.Estado == EstadoRuta.EN_REPARTO)
            throw new ReglaException("RUTA_EN_REPARTO",
                $"La ruta {r.Codigo} ({r.Zona}) está en reparto. Finalízala antes de eliminarla.",
                409, new { campo = "id", valor = r.Codigo, motivo = "En reparto" });
        var entregas = await db.Entregas.Where(x => x.RutaId == id).Select(x => x.Estado).ToListAsync();
        if (entregas.Any(x => x == EstadoEntrega.PREPARADA) && r.Estado == EstadoRuta.PLANIFICADA && r.EliminadoEn is null)
            throw new ReglaException("RUTA_CON_ENTREGAS_PENDIENTES",
                $"La ruta {r.Codigo} tiene {entregas.Count(x => x == EstadoEntrega.PREPARADA)} entrega(s) preparada(s). Reasígnalas a otra ruta antes de eliminarla.",
                409, new { campo = "id", valor = r.Codigo, motivo = "Entregas por despachar" });
        return eliminacion.Eliminar(r, "Ruta", id, motivo, ServicioEliminacion.Vinculos((entregas.Count > 0, "entregas")));
    });

    /// <summary>A domicilio (y en una ruta) responde un repartidor (rol ENTREGA). En retiro en local responde el vendedor (VENTAS)
    /// que atiende al cliente o, si está libre en el local, un repartidor.</summary>
    private async Task Responsable(Guid id, ModalidadEntrega modalidad)
    {
        var local = modalidad == ModalidadEntrega.RETIRO_LOCAL;
        if (!await db.Usuarios.AnyAsync(x => x.Id == id && x.Estado == EstadoUsuario.ACTIVO &&
                x.Roles.Any(r => r.Nombre == "ENTREGA" || (local && r.Nombre == "VENTAS"))))
            throw new ReglaException("RESPONSABLE_INVALIDO", local
                ? "En retiro en local responde un vendedor (Ventas) o un repartidor que esté en el local."
                : "A domicilio responde un repartidor (Responsable de entrega).").ConDetalle("ResponsableId", null, "Entrega seleccionada");
    }

    public Task<Guid> CrearRuta(RutaPeticion p) => unidad.Ejecutar(async () =>
    {
        await Responsable(p.ResponsableId, ModalidadEntrega.DOMICILIO);
        if (!await db.Transportes.AnyAsync(x => x.Id == p.TransporteId && x.Activo && x.EliminadoEn == null))
            throw new ReglaException("TRANSPORTE_INACTIVO", "Selecciona un transporte activo.").ConDetalle("TransporteId", p.TransporteId, "Entrega seleccionada");
        if (p.Fecha.Kind != DateTimeKind.Utc || p.Fecha.Year < 2020)
            throw new ReglaException("FECHA_INVALIDA", "Indica fecha UTC.", 400).ConDetalle("Fecha", p.Fecha, "Entrega seleccionada");
        var ruta = new Ruta
        {
            Codigo = await codigos.SiguienteAsync("RUT"),
            TransporteId = p.TransporteId,
            ResponsableId = p.ResponsableId,
            Fecha = p.Fecha,
            Zona = p.Zona.Trim(),
            Estado = EstadoRuta.PLANIFICADA
        };
        db.Rutas.Add(ruta);
        auditoria.Registrar("CREAR_RUTA", "Ruta", ruta.Id);
        return ruta.Id;
    });

    /// <summary>
    /// Entrega: una PREPARADA se borra de la base y el pedido vuelve a quedar sin entrega, con sus reservas intactas. Una
    /// ENTREGADA, CANCELADA u OBSERVADA ya resuelta va a la papelera. Una DESPACHADA, o una OBSERVADA sin resolver, sigue
    /// en curso y no se elimina: ENTREGA_EN_CURSO.
    /// </summary>
    public Task<EliminacionRespuesta> EliminarEntrega(Guid id, string? motivo) => unidad.Ejecutar(async () =>
    {
        var entrega = await db.Entregas.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Entrega no encontrada.", 404);
        var pedido = await db.Pedidos.Include(x => x.Detalles).SingleAsync(x => x.Id == entrega.PedidoId);
        if (entrega.Estado == EstadoEntrega.DESPACHADA || (entrega.Estado == EstadoEntrega.OBSERVADA && entrega.ResueltaEn is null))
            throw new ReglaException("ENTREGA_EN_CURSO",
                entrega.Estado == EstadoEntrega.DESPACHADA
                    ? $"La entrega del pedido {pedido.Codigo} ya salió y está en curso. Espera su recepción para eliminarla."
                    : $"La entrega del pedido {pedido.Codigo} quedó observada y no tiene resolución comercial. Resuélvela primero.",
                409, new { campo = "id", valor = pedido.Codigo, motivo = entrega.Estado.ToString() });
        var vinculos = ServicioEliminacion.Vinculos(
            (entrega.Estado != EstadoEntrega.PREPARADA, "historial de despacho"),
            (await db.Recepciones.AnyAsync(x => x.EntregaId == id), "recepción"),
            (await db.ControlesFrio.AnyAsync(x => x.EntregaId == id), "controles de frío"));
        if (vinculos.Length == 0)
        {
            pedido.EstadoPreparacion = EstadoPreparacion.PENDIENTE;
            foreach (var detalle in pedido.Detalles.Where(d => d.Estado == EstadoDetalle.PREPARADO))
                detalle.Estado = EstadoDetalle.RESERVADO;
        }
        return eliminacion.Eliminar(entrega, "Entrega", id, motivo, vinculos);
    });

    public Task<Guid> Preparar(EntregaPeticion p) => unidad.Ejecutar(async () =>
    {
        var pedido = await db.Pedidos.Include(x => x.Detalles).SingleOrDefaultAsync(x => x.Id == p.PedidoId)
            ?? throw new ReglaException("NO_ENCONTRADO", "Pedido no encontrado.", 404).ConDetalle("PedidoId", p.PedidoId, "Pedido seleccionado");
        if (pedido.EstadoComercial != EstadoComercial.CONFIRMADO)
            throw new ReglaException("PEDIDO_NO_VIGENTE", "El pedido no está confirmado.").ConDetalle("PedidoId", p.PedidoId, "Pedido " + pedido.Codigo);
        // H-05: un pedido tiene una sola entrega; antes se caía en el mensaje de reservas, que confundía.
        var existente = await db.Entregas.AsNoTracking().Where(e => e.PedidoId == pedido.Id).Select(e => (EstadoEntrega?)e.Estado).FirstOrDefaultAsync();
        if (existente is not null)
            throw new ReglaException("PEDIDO_CON_ENTREGA", "El pedido ya tiene su entrega (" + existente.ToString()!.ToLowerInvariant() + "); no se prepara otra.").ConDetalle("PedidoId", p.PedidoId, "Pedido " + pedido.Codigo);
        if (p.Modalidad != ModalidadEntrega.RETIRO_LOCAL && !actor.Tiene("entregas.administrar"))
            throw new ReglaException("SIN_PERMISO", "Ventas prepara solo retiros en el local; la entrega a domicilio la prepara Administración o Reparto.", 403).ConDetalle("", null, "Pedido " + pedido.Codigo);
        await Responsable(p.ResponsableId, p.Modalidad);
        await ValidarRuta(p.RutaId, p.ResponsableId, p.Modalidad);
        if (p.FechaPrevista.Kind != DateTimeKind.Utc || p.FechaPrevista.Year < 2020 || p.OrdenEnRuta < 1)
            throw new ReglaException("ENTREGA_INVALIDA", "Indica fecha UTC y posición positiva.", 400).ConDetalle("FechaPrevista", p.FechaPrevista, "Pedido " + pedido.Codigo);
        await ReservasCompletas(pedido);
        var entrega = new Entrega
        {
            PedidoId = pedido.Id,
            RutaId = p.RutaId,
            ResponsableId = p.ResponsableId,
            Modalidad = p.Modalidad,
            Estado = EstadoEntrega.PREPARADA,
            PreparadaEn = DateTime.UtcNow,
            Version = 1,
            FechaPrevista = p.FechaPrevista,
            OrdenEnRuta = p.OrdenEnRuta
        };
        pedido.EstadoPreparacion = EstadoPreparacion.PREPARADO;
        // Sprint 6: una línea quitada del pedido con un ajuste queda cancelada.
        foreach (var detalle in pedido.Detalles.Where(d => d.Estado != EstadoDetalle.CANCELADO))
            detalle.Estado = EstadoDetalle.PREPARADO;
        db.Entregas.Add(entrega);
        auditoria.Registrar("PREPARAR_ENTREGA", "Entrega", entrega.Id);
        return entrega.Id;
    });

    /// <summary>Venta en mostrador: el cliente se lleva el producto en el momento. Prepara, despacha y da por entregado el
    /// pedido en un paso (retiro en el local, responde quien vende) y emite la nota de venta. Corre dentro de la venta directa.</summary>
    public async Task<Guid?> EntregarEnMostrador(Guid pedidoId)
    {
        var pedido = await db.Pedidos.Include(x => x.Detalles).Include(x => x.Cliente).SingleAsync(x => x.Id == pedidoId);
        if (await db.Entregas.AnyAsync(e => e.PedidoId == pedido.Id))
            throw new ReglaException("PEDIDO_CON_ENTREGA", "El pedido ya tiene su entrega.").ConDetalle("PedidoId", pedidoId, "Pedido " + pedido.Codigo);
        var reservas = await ReservasCompletas(pedido);
        await finanzas.AutorizarDespacho(pedido.Id);
        var ahora = DateTime.UtcNow;
        var entrega = new Entrega
        {
            PedidoId = pedido.Id,
            ResponsableId = actor.Id,
            Modalidad = ModalidadEntrega.RETIRO_LOCAL,
            Estado = EstadoEntrega.ENTREGADA,
            Version = 1,
            FechaPrevista = ahora,
            PreparadaEn = ahora,
            FechaReal = ahora,
            FechaConfirmacion = ahora,
            Receptor = pedido.Cliente.Nombre,
            ObservacionRecepcion = "Venta en mostrador: el cliente se llevó el producto en el momento.",
            OrdenEnRuta = 1
        };
        foreach (var r in reservas)
        {
            var existencia = (await db.Existencias.FindAsync(r.ExistenciaId))!;
            inventario.Movimiento(existencia, -r.Cantidad, "DESPACHO", r.Id);
            r.Estado = EstadoReserva.CONSUMIDA;
        }
        pedido.EstadoPreparacion = EstadoPreparacion.PREPARADO;
        foreach (var detalle in pedido.Detalles.Where(d => d.Estado != EstadoDetalle.CANCELADO))
            detalle.Estado = EstadoDetalle.PREPARADO;
        db.Entregas.Add(entrega);
        auditoria.Registrar("ENTREGAR_EN_MOSTRADOR " + pedido.Codigo, "Entrega", entrega.Id);
        return await notas.EmitirAutomatica(pedido.Id);
    }

    private async Task ValidarRuta(Guid? rutaId, Guid responsable, ModalidadEntrega modalidad)
    {
        if (modalidad == ModalidadEntrega.DOMICILIO && rutaId is null)
            throw new ReglaException("RUTA_REQUERIDA", "La entrega a domicilio requiere ruta.").ConDetalle("RutaId", null, "Entrega seleccionada");
        if (rutaId is not null)
        {
            var ruta = await db.Rutas.FindAsync(rutaId);
            Validar.NoEliminado(ruta, $"La ruta {ruta?.Codigo}", "rutaId");
            if (ruta is null || ruta.ResponsableId != responsable || ruta.Estado != EstadoRuta.PLANIFICADA)
                throw new ReglaException("RUTA_INVALIDA", "La ruta debe estar planificada y corresponder al responsable.").ConDetalle("RutaId", null, ruta is null ? "Ruta seleccionada" : "Ruta " + ruta.Codigo);
        }
    }

    private async Task<List<Reserva>> ReservasCompletas(Pedido pedido)
    {
        var ids = pedido.Detalles.Select(x => x.Id).ToArray();
        var reservas = await db.Reservas.Where(x => ids.Contains(x.DetallePedidoId) && x.Estado == EstadoReserva.ACTIVA).ToListAsync();
        foreach (var detalle in pedido.Detalles)
            if (reservas.Where(x => x.DetallePedidoId == detalle.Id).Sum(x => x.Cantidad) != detalle.CantidadConfirmada)
                throw new ReglaException("PEDIDO_INCOMPLETO", "Reserva toda la cantidad confirmada de cada producto antes de preparar o despachar.").ConDetalle("FechaComprometida", null, "Pedido " + pedido.Codigo);
        foreach (var r in reservas)
        {
            var existencia = (await db.Existencias.FindAsync(r.ExistenciaId))!;
            await inventario.LoteApto(existencia.LoteId);
            if (existencia.CantidadFisica < r.Cantidad)
                throw new ReglaException("SIN_EXISTENCIA_DISPONIBLE", "Stock físico insuficiente.").ConDetalle("Cantidad", null, "Pedido " + pedido.Codigo);
        }
        return reservas;
    }

    public Task<bool> Despachar(Guid id) => unidad.Ejecutar(async () =>
    {
        var entrega = await Obtener(id);
        VerAsignacion(entrega);
        if (entrega.Estado != EstadoEntrega.PREPARADA)
            throw new ReglaException("ENTREGA_NO_PREPARADA", "Solo se despacha una entrega preparada.").ConDetalle("Id", null, "Entrega seleccionada");
        var pedido = await db.Pedidos.Include(x => x.Detalles).SingleAsync(x => x.Id == entrega.PedidoId);
        if (pedido.EstadoComercial != EstadoComercial.CONFIRMADO)
            throw new ReglaException("PEDIDO_NO_VIGENTE", "El pedido ya no está vigente.").ConDetalle("PedidoId", null, "Pedido " + pedido.Codigo);
        var reservas = await ReservasCompletas(pedido);
        await finanzas.AutorizarDespacho(pedido.Id);
        foreach (var r in reservas)
        {
            var existencia = (await db.Existencias.FindAsync(r.ExistenciaId))!;
            inventario.Movimiento(existencia, -r.Cantidad, "DESPACHO", r.Id);
            r.Estado = EstadoReserva.CONSUMIDA;
        }
        entrega.Estado = EstadoEntrega.DESPACHADA;
        entrega.DespachadaEn = DateTime.UtcNow;
        entrega.Version++;
        if (entrega.RutaId is Guid rutaId)
        {
            var ruta = (await db.Rutas.FindAsync(rutaId))!;
            if (!await db.Transportes.AnyAsync(x => x.Id == ruta.TransporteId && x.Activo))
                throw new ReglaException("TRANSPORTE_INACTIVO", "El transporte fue desactivado.").ConDetalle("TransporteId", null, "Pedido " + pedido.Codigo);
            ruta.Estado = EstadoRuta.EN_REPARTO;
            ruta.SalidaReal ??= DateTime.UtcNow;
        }
        auditoria.Registrar("DESPACHAR", "Entrega", id);
        return true;
    });

    public Task<bool> Reasignar(Guid id, ReasignarPeticion p) => unidad.Ejecutar(async () =>
    {
        Validar.Motivo(p.Motivo);
        var entrega = await Obtener(id);
        await Responsable(p.ResponsableId, entrega.Modalidad);
        if (entrega.Version != p.VersionActual || entrega.Estado is EstadoEntrega.ENTREGADA or EstadoEntrega.OBSERVADA or EstadoEntrega.CANCELADA)
            throw new ReglaException("VERSION_CONFLICTO", "Actualiza la entrega; no se reasigna una recepción finalizada.").ConDetalle("VersionActual", p.VersionActual, "Entrega seleccionada");
        await ValidarRuta(p.RutaId, p.ResponsableId, entrega.Modalidad);
        entrega.ResponsableId = p.ResponsableId;
        entrega.RutaId = p.RutaId;
        entrega.Version++;
        auditoria.Registrar("REASIGNAR: " + p.Motivo.Trim(), "Entrega", id);
        return true;
    });

    public Task<List<ResultadoSincronizacion>> Sincronizar(SincronizarPeticion peticion) => unidad.Ejecutar(async () =>
    {
        var resultados = new List<ResultadoSincronizacion>();
        foreach (var p in peticion.Recepciones)
        {
            if (p.ClaveUnica == Guid.Empty || p.AutorId != actor.Id)
                throw new ReglaException("AUTOR_INVALIDO", "La captura debe pertenecer al usuario autenticado y tener una clave única.", 403).ConDetalle("ResponsableId", null, "Entrega seleccionada");
            var huella = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(p)));
            var anterior = db.Recepciones.Local.FirstOrDefault(x => x.ClaveUnica == p.ClaveUnica)
                ?? await db.Recepciones.SingleOrDefaultAsync(x => x.ClaveUnica == p.ClaveUnica);
            if (anterior is not null)
            {
                if (anterior.AutorId != actor.Id)
                    throw new ReglaException("SIN_PERMISO", "La captura pertenece a otra cuenta.", 403).ConDetalle("", null, "Entrega seleccionada");
                if (anterior.HuellaContenido != huella)
                    throw new ReglaException("CLAVE_REUTILIZADA", "La clave ya corresponde a otro contenido; conserva la captura original.").ConDetalle("ClaveUnica", null, "Entrega seleccionada");
                resultados.Add(new(p.ClaveUnica, anterior.Id, anterior.Estado, true, anterior.FechaSincronizacion));
                continue;
            }
            Validar.FechaReal(p.FechaReal);
            Validar.Cantidad(p.PesoRecibido);
            if (p.Unidad is not "kg" and not "g")
                throw new ReglaException("UNIDAD_PESO_INVALIDA", "El peso de recepción se registra en kg o g.", 400).ConDetalle("UnidadPeso", null, "Entrega seleccionada");
            if (!p.Conforme)
                Validar.Motivo(p.Observacion);
            // H-03: «conforme» significa sin observaciones; una observación obliga a registrarla como observada.
            else if (!string.IsNullOrWhiteSpace(p.Observacion))
                throw new ReglaException("RECEPCION_CONTRADICTORIA", "Una recepción conforme no lleva observaciones. Si hay algo que observar, desmarca «conforme».", 400).ConDetalle("Observacion", null, "Entrega seleccionada");
            var entrega = await Obtener(p.EntregaId);
            VerAsignacion(entrega, estricto: true);
            if (p.Conforme)
                await PesoIgualAlDespachado(entrega.PedidoId, p.PesoRecibido, p.Unidad);
            var conflicto = entrega.Version != p.VersionBase || entrega.Estado != EstadoEntrega.DESPACHADA;
            var r = new Recepcion
            {
                EntregaId = entrega.Id,
                ClaveUnica = p.ClaveUnica,
                VersionBase = p.VersionBase,
                AutorId = actor.Id,
                FechaReal = p.FechaReal,
                PesoRecibido = p.PesoRecibido,
                Unidad = p.Unidad,
                FechaSincronizacion = DateTime.UtcNow,
                Conforme = p.Conforme,
                Receptor = p.Receptor.Trim(),
                Observacion = p.Observacion?.Trim() ?? "",
                HuellaContenido = huella,
                Estado = conflicto ? EstadoRecepcion.CONFLICTO : EstadoRecepcion.CONFIRMADA,
                MotivoConflicto = conflicto ? "La versión o el estado del servidor cambiaron. Requiere revisión humana." : ""
            };
            foreach (var e in p.Evidencias)
            {
                byte[] contenido;
                try
                {
                    contenido = Convert.FromBase64String(e.ContenidoBase64);
                }
                catch (FormatException) { throw new ReglaException("EVIDENCIA_INVALIDA", "La imagen no está codificada en base64 válido.", 400).ConDetalle("Evidencias", null, "Entrega seleccionada"); }
                var png = contenido.Length > 8 && contenido.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
                var jpg = contenido.Length > 4 && contenido[0] == 255 && contenido[1] == 216 && contenido[2] == 255;
                if (contenido.Length > 524288 || !((e.Tipo == "image/png" && png) || (e.Tipo == "image/jpeg" && jpg)))
                    throw new ReglaException("EVIDENCIA_INVALIDA", "Adjunta imágenes JPEG o PNG de hasta 512 KiB.", 400).ConDetalle("Evidencias", null, "Entrega seleccionada");
                try
                {
                    using var archivo = new MemoryStream(contenido);
                    using var imagen = PdfSharp.Drawing.XImage.FromStream(archivo);
                    if (imagen.PixelWidth > 8000 || imagen.PixelHeight > 8000)
                        throw new ReglaException("EVIDENCIA_INVALIDA", "Reduce la imagen a un máximo de 8000 píxeles por lado.", 400).ConDetalle("Evidencias", null, "Entrega seleccionada");
                }
                catch (ReglaException) { throw; }
                catch (Exception) { throw new ReglaException("EVIDENCIA_INVALIDA", "La imagen está dañada o no es compatible.", 400).ConDetalle("Evidencias", null, "Entrega seleccionada"); }
                db.EvidenciasRecepcion.Add(new EvidenciaRecepcion
                {
                    RecepcionId = r.Id,
                    Tipo = e.Tipo,
                    Contenido = contenido,
                    Sha256 = Convert.ToHexString(SHA256.HashData(contenido))
                });
            }
            db.Recepciones.Add(r);
            if (!conflicto)
                await Aplicar(entrega, r);
            auditoria.Registrar(conflicto ? "RECEPCION_EN_CONFLICTO" : "CONFIRMAR_RECEPCION", "Recepcion", r.Id);
            resultados.Add(new(p.ClaveUnica, r.Id, r.Estado, false, r.FechaSincronizacion));
        }
        return resultados;
    });

    /// <summary>H-03 (decisión del equipo): un peso recibido distinto del despachado impide la conformidad; la recepción se
    /// registra como observada y se resuelve después (H-04). Solo se compara cuando todo el pedido se vende por peso (kg o g).</summary>
    private async Task PesoIgualAlDespachado(Guid pedidoId, decimal pesoRecibido, string unidad)
    {
        static decimal Kilos(decimal cantidad, string unidad) => unidad == "g" ? cantidad / 1000m : cantidad;
        var detalles = await db.DetallesPedido.AsNoTracking().Where(x => x.PedidoId == pedidoId)
            .Select(x => new { x.CantidadConfirmada, x.Unidad, x.Estado }).ToListAsync();
        // Sprint 6: las líneas quitadas con un ajuste no se entregan.
        detalles = detalles.Where(x => x.Estado != EstadoDetalle.CANCELADO).ToList();
        if (detalles.Count == 0 || detalles.Any(x => x.Unidad is not "kg" and not "g"))
            return;
        var despachado = detalles.Sum(x => Kilos(x.CantidadConfirmada, x.Unidad));
        var recibido = Kilos(pesoRecibido, unidad);
        if (Math.Abs(despachado - recibido) > 0.0005m)
        {
            var bo = System.Globalization.CultureInfo.GetCultureInfo("es-BO");
            throw new ReglaException("PESO_DISTINTO",
                $"El peso recibido ({recibido.ToString("0.000", bo)} kg) no coincide con el despachado ({despachado.ToString("0.000", bo)} kg). " +
                "Registra la recepción como observada y anota la diferencia.", 400).ConDetalle("PesoRecibido", null, "Entrega seleccionada");
        }
    }

    private async Task Aplicar(Entrega entrega, Recepcion recepcion)
    {
        recepcion.SaldoPendienteAlConfirmar = (await finanzas.Saldos(pedidoId: entrega.PedidoId)).Sum(x => x.Saldo);
        entrega.Estado = recepcion.Conforme ? EstadoEntrega.ENTREGADA : EstadoEntrega.OBSERVADA;
        entrega.FechaReal = recepcion.FechaReal;
        entrega.FechaConfirmacion = DateTime.UtcNow;
        entrega.Receptor = recepcion.Receptor;
        entrega.ObservacionRecepcion = recepcion.Observacion;
        entrega.Version++;
        // Sprint 6: la nota de venta sale sola al entregar conforme.
        if (entrega.Estado == EstadoEntrega.ENTREGADA)
            await notas.EmitirAutomatica(entrega.PedidoId);
    }

    public Task<bool> Revisar(Guid id, RevisarRecepcionPeticion p) => unidad.Ejecutar(async () =>
    {
        Validar.Motivo(p.Motivo);
        var r = await db.Recepciones.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Recepción no encontrada.", 404).ConDetalle("Id", null, "Recepción seleccionada");
        if (r.Estado != EstadoRecepcion.CONFLICTO)
            throw new ReglaException("RECEPCION_NO_PENDIENTE", "Solo se revisan capturas en conflicto.").ConDetalle("Id", null, "Entrega seleccionada");
        var entrega = await Obtener(r.EntregaId);
        if (entrega.Version != p.VersionActual)
            throw new ReglaException("VERSION_CONFLICTO", "La entrega cambió; vuelve a revisarla.").ConDetalle("VersionActual", p.VersionActual, "Entrega seleccionada");
        if (p.Aplicar)
        {
            if (entrega.Estado != EstadoEntrega.DESPACHADA || await db.Recepciones.AnyAsync(x => x.EntregaId == entrega.Id && x.Estado == EstadoRecepcion.CONFIRMADA))
                throw new ReglaException("RECEPCION_NO_APLICABLE", "La entrega ya tiene recepción o no está despachada.").ConDetalle("VersionActual", p.VersionActual, "Entrega seleccionada");
            await Aplicar(entrega, r);
            r.Estado = EstadoRecepcion.CONFIRMADA;
        }
        else
            r.Estado = EstadoRecepcion.DESCARTADA;
        r.RevisadaPorId = actor.Id;
        r.RevisadaEn = DateTime.UtcNow;
        r.Resolucion = p.Motivo.Trim();
        auditoria.Registrar("REVISAR_RECEPCION", "Recepcion", id);
        return true;
    });

    public Task<bool> FinalizarRuta(Guid id) => unidad.Ejecutar(async () =>
    {
        var ruta = await db.Rutas.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Ruta no encontrada.", 404).ConDetalle("Id", null, "Ruta seleccionada");
        if (ruta.ResponsableId != actor.Id && !actor.GestionGlobal && !actor.Principal.IsInRole("ADMINISTRADOR"))
            throw new ReglaException("SIN_PERMISO", "Ruta de otro responsable.", 403).ConDetalle("", null, ruta is null ? "Ruta seleccionada" : "Ruta " + ruta.Codigo);
        if (ruta.Estado == EstadoRuta.FINALIZADA || !await db.Entregas.AnyAsync(x => x.RutaId == id)
            || await db.Entregas.AnyAsync(x => x.RutaId == id && x.Estado != EstadoEntrega.ENTREGADA && x.Estado != EstadoEntrega.OBSERVADA && x.Estado != EstadoEntrega.CANCELADA)
            || await (from r in db.Recepciones join e in db.Entregas on r.EntregaId equals e.Id where e.RutaId == id && r.Estado == EstadoRecepcion.CONFLICTO select r.Id).AnyAsync())
            throw new ReglaException("RUTA_PENDIENTE", "La ruta requiere recepciones sincronizadas y conflictos resueltos.").ConDetalle("Id", null, ruta is null ? "Ruta seleccionada" : "Ruta " + ruta.Codigo);
        ruta.Estado = EstadoRuta.FINALIZADA;
        ruta.RetornoReal = DateTime.UtcNow;
        auditoria.Registrar("FINALIZAR_RUTA", "Ruta", id);
        return true;
    });

    public async Task<Entrega> Obtener(Guid id) => await db.Entregas.FindAsync(id)
        ?? throw new ReglaException("NO_ENCONTRADO", "Entrega no encontrada.", 404).ConDetalle("EntregaId", null, "Entrega seleccionada");

    public void VerAsignacion(Entrega entrega, bool estricto = false)
    {
        if (entrega.ResponsableId != actor.Id && (estricto || (!actor.GestionGlobal && !actor.Principal.IsInRole("ADMINISTRADOR"))))
            throw new ReglaException("SIN_PERMISO", "La entrega no está asignada a tu cuenta.", 403).ConDetalle("", null, "Entrega seleccionada");
    }
}
