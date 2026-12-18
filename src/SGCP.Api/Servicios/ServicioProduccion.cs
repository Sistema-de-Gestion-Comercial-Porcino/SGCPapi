using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Contratos.Respuestas;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Entidades;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Patrones.Produccion;
using SGCP.Api.Seguridad;

namespace SGCP.Api.Servicios;

public class ServicioProduccion(SgcpContext db, UnidadTrabajo unidad, ActorActual actor,
    ServicioAuditoria auditoria, ServicioInventario inventario, SelectorFabrica fabricas, GeneradorCodigo codigos,
    ServicioEliminacion eliminacion)
{
    public Task<Guid> Animal(Guid? id, AnimalPeticion p) => unidad.Ejecutar(async () =>
    {
        Validar.Cantidad(p.PesoIngreso);
        var x = id is null ? new Animal { Estado = EstadoAnimal.PENDIENTE, FechaIngreso = DateTime.UtcNow, Activo = true }
            : await db.Animales.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Animal no encontrado.", 404).ConDetalle("Id", null, "Animal seleccionado");
        if (id is not null && await db.ControlesSanitarios.AnyAsync(c => c.AnimalId == id))
            throw new ReglaException("ANIMAL_CON_HISTORIAL", "La identificación y procedencia se conservan tras el control sanitario.").ConDetalle("Identificacion", p.Identificacion, "Animal " + x.Identificacion);
        x.Identificacion = p.Identificacion.Trim();
        x.Procedencia = p.Procedencia.Trim();
        x.Proveedor = p.Proveedor.Trim();
        x.PesoIngreso = p.PesoIngreso;
        if (id is null)
            db.Animales.Add(x);
        auditoria.Registrar(id is null ? "ALTA" : "EDITAR", "Animal", x.Id);
        return x.Id;
    });

    public Task<bool> CambiarEstadoAnimal(Guid id, bool activo) => unidad.Ejecutar(async () =>
    {
        var animal = await db.Animales.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Animal no encontrado.", 404).ConDetalle("Id", null, "Animal seleccionado");
        if (!activo && await db.OrdenesProduccion.AnyAsync(x => x.AnimalId == id &&
            (x.Estado == EstadoOrdenProduccion.PLANIFICADA || x.Estado == EstadoOrdenProduccion.EN_PROCESO)))
            throw new ReglaException("ANIMAL_EN_PRODUCCION", "Anula o concluye primero la orden pendiente.").ConDetalle("Activo", null, animal is null ? "Animal seleccionado" : "Animal " + animal.Identificacion);
        if (activo)
            Validar.NoEliminado(animal, $"El animal {animal.Identificacion}", "id");
        animal.Activo = activo;
        auditoria.Registrar(activo ? "ACTIVAR" : "DESACTIVAR", "Animal", id);
        return true;
    });

    public Task<Guid> Sanidad(Guid id, SanidadPeticion p) => unidad.Ejecutar(async () =>
    {
        Validar.FechaReal(p.Fecha);
        var animal = await db.Animales.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Animal no encontrado.", 404).ConDetalle("Id", null, "Animal seleccionado");
        // Un animal rechazado o faenado ya no admite controles: ni un «Aprobado» que lo rehabilite ni un segundo rechazo
        // que duplique la incidencia.
        if (animal.Estado == EstadoAnimal.BLOQUEADO)
            throw new ReglaException("ANIMAL_NO_REHABILITABLE", p.Resultado == ResultadoSanitario.APROBADO
                ? "No se revierte un bloqueo ni un faeneo mediante otro control."
                : "El animal ya está rechazado: su incidencia está registrada y no se rechaza otra vez.").ConDetalle("Resultado", p.Resultado, animal is null ? "Animal seleccionado" : "Animal " + animal.Identificacion);
        if (animal.Estado == EstadoAnimal.FAENADO)
            throw new ReglaException("ANIMAL_NO_REHABILITABLE", "No se revierte un bloqueo ni un faeneo mediante otro control.").ConDetalle("Resultado", p.Resultado, animal is null ? "Animal seleccionado" : "Animal " + animal.Identificacion);
        if (await db.ControlesSanitarios.AnyAsync(x => x.AnimalId == id && x.Fecha >= p.Fecha))
            throw new ReglaException("CONTROL_FUERA_DE_ORDEN", "La fecha debe ser posterior al último control.").ConDetalle("Fecha", p.Fecha, animal is null ? "Animal seleccionado" : "Animal " + animal.Identificacion);
        var observacion = p.Observacion?.Trim() ?? "";
        if (p.Resultado == ResultadoSanitario.RECHAZADO && observacion.Length < 3)
            throw new ReglaException("MOTIVO_REQUERIDO", animal.Estado == EstadoAnimal.APTO
                ? "El animal estaba apto: explica en la observación qué le pasó para rechazarlo ahora."
                : "Explica en la observación el motivo del rechazo.", 400).ConDetalle("Observacion", p.Observacion, animal is null ? "Animal seleccionado" : "Animal " + animal.Identificacion);
        var estadoAnterior = animal.Estado;
        var c = new ControlSanitario { AnimalId = id, Resultado = p.Resultado, Fecha = p.Fecha, Observacion = observacion, ResponsableId = actor.Id };
        db.ControlesSanitarios.Add(c);
        animal.Estado = p.Resultado == ResultadoSanitario.APROBADO ? EstadoAnimal.APTO : EstadoAnimal.BLOQUEADO;
        if (p.Resultado == ResultadoSanitario.RECHAZADO)
        {
            var motivo = estadoAnterior == EstadoAnimal.APTO ? "Pasó de apto a rechazado: " + observacion : observacion;
            db.Incidencias.Add(new Incidencia { AnimalId = id, Motivo = motivo, Fecha = DateTime.UtcNow, ResponsableId = actor.Id });
            var ordenes = await db.OrdenesProduccion.Where(x => x.AnimalId == id).ToListAsync();
            foreach (var orden in ordenes)
            {
                if (orden.Estado is not (EstadoOrdenProduccion.CONFIRMADA or EstadoOrdenProduccion.ANULADA))
                    orden.Estado = EstadoOrdenProduccion.BLOQUEADA;
                foreach (var lote in await db.Lotes.Where(x => x.OrdenProduccionId == orden.Id).Select(x => x.Id).ToListAsync())
                    await inventario.BloquearLote(lote, observacion);
            }
        }
        auditoria.Registrar("CONTROL_SANITARIO", "Animal", id);
        return c.Id;
    });

    private async Task AnimalApto(Guid? id)
    {
        var animal = id is null ? null : await db.Animales.FindAsync(id);
        if (animal is null || !animal.Activo || animal.Estado != EstadoAnimal.APTO)
            throw new ReglaException("ANIMAL_RECHAZADO", "Se requiere un animal activo con control sanitario aprobado.").ConDetalle("AnimalId", null, animal is null ? "Animal seleccionado" : "Animal " + animal.Identificacion);
    }

    public Task<Guid> Crear(OrdenPeticion p) => unidad.Ejecutar(async () =>
    {
        Validar.Previstas(p.InicioPrevisto, p.FinPrevisto);
        if (p.Tipo == TipoOrdenProduccion.FAENEO)
            await AnimalApto(p.AnimalId);
        else if (p.AnimalId is not null)
            throw new ReglaException("ORDEN_INVALIDA", "La fabricación utiliza insumos, no un animal.", 400);
        var orden = new OrdenProduccion
        {
            Codigo = await codigos.SiguienteAsync("OP"),
            Tipo = p.Tipo,
            AnimalId = p.AnimalId,
            Estado = EstadoOrdenProduccion.PLANIFICADA,
            InicioPrevisto = p.InicioPrevisto,
            FinPrevisto = p.FinPrevisto,
            FechaCreacion = DateTime.UtcNow,
            ResponsableId = actor.Id,
            Observacion = (p.Observacion?.Trim() ?? "")
        };
        db.OrdenesProduccion.Add(orden);
        var previsiones = p.Previsiones ?? [];
        for (var i = 0; i < previsiones.Count; i++)
        {
            var prevision = previsiones[i];
            var campo = $"Previsiones[{i}].ProductoId";
            Validar.Cantidad(prevision.CantidadEstimada);
            var producto = await db.Productos.Include(x => x.ClasificacionProducto).SingleOrDefaultAsync(x => x.Id == prevision.ProductoId)
                ?? throw new ReglaException("PRODUCTO_NO_ENCONTRADO",
                    $"El producto de la previsión {i + 1} no existe. Actualiza la lista de productos y elígelo de nuevo.", 404,
                    new { campo, valor = prevision.ProductoId, motivo = "No existe" });
            var familia = p.Tipo == TipoOrdenProduccion.FAENEO ? TipoProducto.CARNE_FRESCA : TipoProducto.DERIVADO;
            if (!producto.ClasificacionProducto.Activo)
                throw new ReglaException("PREVISION_CLASIFICACION_INACTIVA",
                    $"La clasificación «{producto.ClasificacionProducto.Nombre}» del producto «{producto.Nombre}» está inactiva: actívala en Clasificaciones (y luego el producto) o quita el producto de la orden.", 409,
                    new { campo, valor = producto.Nombre, motivo = "Clasificación inactiva" });
            if (!producto.Activo)
                throw new ReglaException("PREVISION_PRODUCTO_INACTIVO",
                    $"El producto «{producto.Nombre}» está inactivo: actívalo en Productos o quítalo de la orden.", 409,
                    new { campo, valor = producto.Nombre, motivo = "Inactivo" });
            if (producto.UnidadVenta != prevision.Unidad)
                throw new ReglaException("PREVISION_UNIDAD_INCOMPATIBLE",
                    $"“{producto.Nombre}” se vende en {producto.UnidadVenta} y la previsión dice {prevision.Unidad}.", 400,
                    new { campo = $"Previsiones[{i}].Unidad", valor = prevision.Unidad, motivo = $"Se espera {producto.UnidadVenta}" });
            if (producto.ClasificacionProducto.Familia != familia)
                throw new ReglaException("PREVISION_FAMILIA_INCOMPATIBLE",
                    p.Tipo == TipoOrdenProduccion.FAENEO
                        ? $"Una orden de faeneo solo prevé carne fresca; “{producto.Nombre}” es {Familia(producto.ClasificacionProducto.Familia)}."
                        : $"Una orden de fabricación solo prevé derivados; “{producto.Nombre}” es {Familia(producto.ClasificacionProducto.Familia)}.", 400,
                    new { campo, valor = producto.Nombre, motivo = "Familia incompatible" });
            db.PrevisionesProducto.Add(new PrevisionProducto
            {
                OrdenProduccionId = orden.Id,
                ProductoId = producto.Id,
                CantidadEstimada = prevision.CantidadEstimada,
                Unidad = prevision.Unidad
            });
        }
        auditoria.Registrar("PROGRAMAR", "OrdenProduccion", orden.Id);
        return orden.Id;
    });

    public Task<bool> Iniciar(Guid id) => unidad.Ejecutar(async () =>
    {
        var orden = await Orden(id);
        if (orden.Estado != EstadoOrdenProduccion.PLANIFICADA)
            throw new ReglaException("TRANSICION_INVALIDA", "La orden debe estar planificada.").ConDetalle("Id", null, "Orden " + orden.Codigo);
        if (orden.Tipo == TipoOrdenProduccion.FAENEO)
            await AnimalApto(orden.AnimalId);
        orden.InicioReal = DateTime.UtcNow;
        orden.Estado = EstadoOrdenProduccion.EN_PROCESO;
        auditoria.Registrar("INICIAR", "OrdenProduccion", id);
        return true;
    });

    public Task<Guid> Consumir(Guid id, InsumoPeticion p) => unidad.Ejecutar(async () =>
    {
        Validar.Cantidad(p.Cantidad);
        if (p.ReferenciaUnica == Guid.Empty)
            throw new ReglaException("REFERENCIA_REQUERIDA", "Envía una referencia UUID del consumo y consérvala al reintentar.", 400);
        var anterior = await db.InsumosProduccion.SingleOrDefaultAsync(x => x.ReferenciaUnica == p.ReferenciaUnica);
        if (anterior is not null)
        {
            if (anterior.OrdenProduccionId != id || anterior.ExistenciaId != p.ExistenciaId || anterior.Cantidad != p.Cantidad)
                throw new ReglaException("CLAVE_REUTILIZADA", "La referencia pertenece a otro consumo.");
            return anterior.Id;
        }
        var orden = await Orden(id);
        if (orden.Tipo != TipoOrdenProduccion.FABRICACION || orden.Estado != EstadoOrdenProduccion.EN_PROCESO)
            throw new ReglaException("ORDEN_NO_CONSUMIBLE", "Solo una fabricación en proceso registra consumo real.");
        var existencia = await db.Existencias.FindAsync(p.ExistenciaId) ?? throw new ReglaException("SIN_EXISTENCIA_DISPONIBLE",
            "El insumo elegido ya no tiene existencia física. Actualiza la lista y elige otro lote.", 409,
            new { campo = "ExistenciaId", valor = p.ExistenciaId, motivo = "Sin existencia" });
        var lote = (await db.Lotes.FindAsync(existencia.LoteId))!;
        var producto = (await db.Productos.FindAsync(lote.ProductoId))!;
        var disponible = await inventario.Disponible(existencia);
        if (disponible < p.Cantidad)
            throw new ReglaException("SIN_EXISTENCIA_DISPONIBLE",
                $"El lote {lote.Codigo} de “{producto.Nombre}” tiene {Numero(disponible)} {lote.Unidad}; pediste {Numero(p.Cantidad)} {lote.Unidad}.", 409,
                new { campo = "Cantidad", valor = p.Cantidad, motivo = $"Disponible {Numero(disponible)} {lote.Unidad}" });
        var insumo = new InsumoProduccion { ReferenciaUnica = p.ReferenciaUnica, OrdenProduccionId = id, ExistenciaId = existencia.Id, Cantidad = p.Cantidad, Unidad = lote.Unidad, Fecha = DateTime.UtcNow, ResponsableId = actor.Id };
        db.InsumosProduccion.Add(insumo);
        inventario.Movimiento(existencia, -p.Cantidad, "CONSUMO", insumo.Id);
        auditoria.Registrar("CONSUMO_REAL", "InsumoProduccion", insumo.Id);
        return insumo.Id;
    });

    public Task<Guid[]> Confirmar(Guid id, ConfirmarProduccionPeticion p) => unidad.Ejecutar(async () =>
    {
        var orden = await Orden(id);
        if (orden.Estado != EstadoOrdenProduccion.EN_PROCESO)
            throw new ReglaException("ORDEN_NO_CONFIRMABLE", "La orden debe estar en proceso y sin bloqueos.");
        string origen = "";
        if (orden.Tipo == TipoOrdenProduccion.FAENEO)
        {
            await AnimalApto(orden.AnimalId);
            var animal = (await db.Animales.FindAsync(orden.AnimalId))!;
            origen = animal.Identificacion + " · " + animal.Procedencia;
            animal.Estado = EstadoAnimal.FAENADO;
        }
        else
        {
            var consumos = await db.InsumosProduccion.Where(x => x.OrdenProduccionId == id).ToListAsync();
            if (consumos.Count == 0)
                throw new ReglaException("SIN_CONSUMOS", "Registra los insumos realmente consumidos.");
            foreach (var consumo in consumos)
            {
                var existencia = (await db.Existencias.FindAsync(consumo.ExistenciaId))!;
                await inventario.LoteApto(existencia.LoteId);
            }
        }
        var ids = new List<Guid>();
        for (var i = 0; i < p.Resultados.Count; i++)
        {
            var r = p.Resultados[i];
            var campo = $"Resultados[{i}].ProductoId";
            Validar.Previstas(DateTime.UtcNow, r.Vencimiento);
            var producto = await db.Productos.Include(x => x.ClasificacionProducto).SingleOrDefaultAsync(x => x.Id == r.ProductoId)
                ?? throw new ReglaException("PRODUCTO_NO_ENCONTRADO",
                    $"El producto del resultado {i + 1} no existe. Actualiza la lista de productos y elígelo de nuevo.", 404,
                    new { campo, valor = r.ProductoId, motivo = "No existe" });
            if (!producto.ClasificacionProducto.Activo)
                throw new ReglaException("PRODUCTO_NO_ACTIVO",
                    $"La clasificación “{producto.ClasificacionProducto.Nombre}” del producto “{producto.Nombre}” está inactiva: actívala en Clasificaciones (y luego el producto) o quita el producto.", 409,
                    new { campo, valor = producto.Nombre, motivo = "Clasificación inactiva" });
            if (!producto.Activo)
                throw new ReglaException("PRODUCTO_NO_ACTIVO",
                    $"El producto “{producto.Nombre}” está inactivo: actívalo en Productos o quítalo de los resultados.", 409,
                    new { campo, valor = producto.Nombre, motivo = "Inactivo" });
            // El código del lote lo pone el sistema (LOT-…) salvo que se envíe uno; la etiqueta impresa sale de aquí.
            var codigoLote = string.IsNullOrWhiteSpace(r.CodigoLote) ? await codigos.SiguienteAsync("LOT") : r.CodigoLote.Trim();
            var (lote, resultado) = fabricas.Para(orden.Tipo).Crear(orden, producto, codigoLote, r.Vencimiento, origen);
            db.Lotes.Add(lote);
            db.ResultadosProduccion.Add(resultado);
            ids.Add(lote.Id);
        }
        orden.FinReal = DateTime.UtcNow;
        orden.Estado = EstadoOrdenProduccion.CONFIRMADA;
        auditoria.Registrar("CONFIRMAR_RESULTADOS_SIN_STOCK", "OrdenProduccion", id);
        return ids.ToArray();
    });

    public Task<bool> Anular(Guid id, string motivo) => unidad.Ejecutar(async () =>
    {
        Validar.Motivo(motivo);
        var orden = await Orden(id);
        if (orden.Estado == EstadoOrdenProduccion.CONFIRMADA || orden.Estado == EstadoOrdenProduccion.ANULADA)
            throw new ReglaException("TRANSICION_INVALIDA", "No se anulan órdenes confirmadas o ya anuladas.").ConDetalle("Id", null, "Orden " + orden.Codigo);
        // El consumo mezcla los insumos en el producto fabricado: no se separan ni se devuelven a su existencia.
        if (await db.InsumosProduccion.AnyAsync(x => x.OrdenProduccionId == id))
            throw new ReglaException("ORDEN_CON_CONSUMOS", "La orden ya consumió insumos: el consumo es irreversible y la orden no se anula. Confirma el resultado con lo realmente obtenido y pésalo en almacén.").ConDetalle("Motivo", null, "Orden " + orden.Codigo);
        orden.Estado = EstadoOrdenProduccion.ANULADA;
        orden.Observacion = motivo.Trim();
        auditoria.Registrar("ANULAR", "OrdenProduccion", id);
        return true;
    });

    private async Task<OrdenProduccion> Orden(Guid id) => await db.OrdenesProduccion.FindAsync(id)
        ?? throw new ReglaException("NO_ENCONTRADO", "Orden no encontrada.", 404).ConDetalle("Id", null, "Orden seleccionada");

    /// <summary>
    /// Orden de producción: una PLANIFICADA o ANULADA sin consumos ni resultados se borra junto con sus previsiones. Una
    /// CONFIRMADA o BLOQUEADA, o una con consumos o lotes, va a la papelera: los lotes y su trazabilidad la siguen nombrando.
    /// Una orden EN_PROCESO no se elimina: ORDEN_EN_PROCESO (confirmarla o anularla primero).
    /// </summary>
    public Task<EliminacionRespuesta> EliminarOrden(Guid id, string? motivo) => unidad.Ejecutar(async () =>
    {
        var orden = await Orden(id);
        if (orden.Estado == EstadoOrdenProduccion.EN_PROCESO)
            throw new ReglaException("ORDEN_EN_PROCESO",
                $"La orden {orden.Codigo} está en proceso. Confírmala con lo realmente obtenido o anúlala antes de eliminarla.",
                409, new { campo = "id", valor = orden.Codigo, motivo = "En proceso" });
        var vinculos = ServicioEliminacion.Vinculos(
            (orden.Estado is EstadoOrdenProduccion.CONFIRMADA or EstadoOrdenProduccion.BLOQUEADA, "resultados confirmados"),
            (await db.InsumosProduccion.AnyAsync(x => x.OrdenProduccionId == id), "consumos de insumos"),
            (await db.ResultadosProduccion.AnyAsync(x => x.OrdenProduccionId == id), "resultados confirmados"),
            (await db.Lotes.AnyAsync(x => x.OrdenProduccionId == id), "lotes"));
        var previsiones = await db.PrevisionesProducto.Where(x => x.OrdenProduccionId == id).ToListAsync();
        return eliminacion.Eliminar(orden, "OrdenProduccion", id, motivo, vinculos, previsiones);
    });

    /// <summary>
    /// Animal: se borra si no tiene controles sanitarios, incidencias ni órdenes; con historial va a la papelera e inactivo.
    /// No se elimina mientras tenga una orden PLANIFICADA o EN_PROCESO.
    /// </summary>
    public Task<EliminacionRespuesta> EliminarAnimal(Guid id, string? motivo) => unidad.Ejecutar(async () =>
    {
        var animal = await db.Animales.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Animal no encontrado.", 404);
        var pendiente = await db.OrdenesProduccion.Where(x => x.AnimalId == id &&
            (x.Estado == EstadoOrdenProduccion.PLANIFICADA || x.Estado == EstadoOrdenProduccion.EN_PROCESO)).Select(x => x.Codigo).FirstOrDefaultAsync();
        if (pendiente is not null)
            throw new ReglaException("ANIMAL_EN_PRODUCCION",
                $"El animal {animal.Identificacion} está en la orden {pendiente}, que sigue pendiente. Anúlala o confírmala antes de eliminarlo.",
                409, new { campo = "id", valor = animal.Identificacion, motivo = "Orden pendiente" });
        var vinculos = ServicioEliminacion.Vinculos(
            (await db.ControlesSanitarios.AnyAsync(x => x.AnimalId == id), "controles sanitarios"),
            (await db.Incidencias.AnyAsync(x => x.AnimalId == id), "incidencias"),
            (await db.OrdenesProduccion.AnyAsync(x => x.AnimalId == id), "órdenes de producción"));
        animal.Activo = false;
        return eliminacion.Eliminar(animal, "Animal", id, motivo, vinculos);
    });

    /// <summary>
    /// Control sanitario: solo se borra el último control de un animal que no tiene órdenes ni fue faenado, y el animal vuelve
    /// al estado que le dio el control anterior (o a PENDIENTE si era el único). Un rechazo que abrió una incidencia, un
    /// control que no es el último o el de un animal con orden se conservan: CONTROL_SANITARIO_CON_HISTORIAL.
    /// </summary>
    public Task<EliminacionRespuesta> EliminarControlSanitario(Guid animalId, Guid id, string? motivo) => unidad.Ejecutar(async () =>
    {
        var animal = await db.Animales.FindAsync(animalId) ?? throw new ReglaException("NO_ENCONTRADO", "Animal no encontrado.", 404);
        var control = await db.ControlesSanitarios.SingleOrDefaultAsync(x => x.Id == id && x.AnimalId == animalId)
            ?? throw new ReglaException("NO_ENCONTRADO", "Control sanitario no encontrado.", 404);
        ServicioEliminacion.Motivo(motivo);
        var controles = await db.ControlesSanitarios.Where(x => x.AnimalId == animalId && x.Id != id).OrderByDescending(x => x.Fecha).ToListAsync();
        string? razon = null;
        if (controles.Any(x => x.Fecha > control.Fecha))
            razon = "no es el último control del animal";
        else if (animal.Estado == EstadoAnimal.FAENADO || await db.OrdenesProduccion.AnyAsync(x => x.AnimalId == animalId))
            razon = "el animal ya tiene una orden de producción";
        else if (control.Resultado == ResultadoSanitario.RECHAZADO && await db.Incidencias.AnyAsync(x => x.AnimalId == animalId && x.Fecha >= control.Fecha))
            razon = "el rechazo abrió una incidencia";
        if (razon is not null)
            throw new ReglaException("CONTROL_SANITARIO_CON_HISTORIAL",
                $"El control del {control.Fecha.AddHours(-4):dd/MM/yyyy HH:mm} del animal {animal.Identificacion} se conserva porque {razon}. Registra un control nuevo si cambió su estado.",
                409, new { campo = "id", valor = animal.Identificacion, motivo = razon });
        var anterior = controles.FirstOrDefault();
        animal.Estado = anterior is null ? EstadoAnimal.PENDIENTE
            : anterior.Resultado == ResultadoSanitario.APROBADO ? EstadoAnimal.APTO : EstadoAnimal.BLOQUEADO;
        return eliminacion.Eliminar(control, "ControlSanitario", id, motivo, []);
    });

    /// <summary>Familia en palabras para los mensajes: «carne fresca», «un derivado» o «un insumo».</summary>
    private static string Familia(TipoProducto familia) => familia switch
    {
        TipoProducto.CARNE_FRESCA => "carne fresca",
        TipoProducto.DERIVADO => "un derivado",
        _ => "un insumo"
    };

    /// <summary>Cantidad para los mensajes, con coma decimal (3 · 2,5 · 0,125).</summary>
    private static string Numero(decimal valor) =>
        valor.ToString("#,##0.###", System.Globalization.CultureInfo.GetCultureInfo("es-BO"));
}
