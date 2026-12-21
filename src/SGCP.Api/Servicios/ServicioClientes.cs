using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Contratos.Respuestas;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Entidades;
using SGCP.Api.Dominio.Enumeraciones;
namespace SGCP.Api.Servicios;

public class ServicioClientes(SgcpContext db, UnidadTrabajo unidad, ServicioAuditoria auditoria, ServicioEliminacion eliminacion)
{
    public Task<Cliente> Guardar(Guid? id, ClientePeticion p) => unidad.Ejecutar(async () =>
    {
        var c = id is null ? new Cliente { FechaAlta = DateTime.UtcNow } : await db.Clientes.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO",
                "Cliente no encontrado.",
                404).ConDetalle("ClienteId", null, "Registro " + p.Nombre);
        c.Nombre = p.Nombre.Trim();
        // El tipo sale del catálogo de tipos de cliente. Un cliente que ya tenía un tipo que luego se desactivó lo conserva.
        var tipo = p.Tipo.Trim();
        var delCatalogo = await db.TiposCliente.AsNoTracking().Where(x => x.Nombre == tipo).Select(x => new { x.Nombre, x.Activo }).FirstOrDefaultAsync();
        if (delCatalogo is null || (!delCatalogo.Activo && c.Tipo != delCatalogo.Nombre))
            throw ReglaException.EnCampo("TIPO_CLIENTE_INVALIDO", "Elige un tipo de cliente de la lista. Si falta uno, agrégalo en «Tipos de cliente».", "Tipo", p.Tipo);
        c.Tipo = delCatalogo.Nombre;
        c.Correo = p.Correo?.Trim().ToLowerInvariant() ?? "";
        c.Telefono = p.Telefono.Trim();
        c.Direccion = p.Direccion?.Trim() ?? "";
        var documento = System.Text.RegularExpressions.Regex.Replace(p.IdentificacionFiscal?.Trim().ToUpperInvariant() ?? "", @"\s+", "");
        if (id is not null && (c.IdentificacionFiscal != documento || c.TipoDocumento != p.TipoDocumento))
            auditoria.Registrar("CORREGIR_DOCUMENTO", "Cliente", c.Id);
        c.IdentificacionFiscal = documento;
        c.TipoDocumento = p.TipoDocumento;
        c.CondicionHabitual = p.CondicionHabitual;
        c.Observaciones = p.Observaciones ?? "";
        // Sprint 6 · null deja el consentimiento como estaba (clientes anteriores de la API).
        if (p.RecibeOfertas is bool ofertas && ofertas != c.RecibeOfertas)
        {
            (c.RecibeOfertas, c.RecibeOfertasDesde) = (ofertas, ofertas ? DateTime.UtcNow : null);
            if (id is not null) auditoria.Registrar(ofertas ? "ACEPTA_OFERTAS" : "NO_ACEPTA_OFERTAS", "Cliente", c.Id);
        }
        if (c.IdentificacionFiscal != ""
            && await db.Clientes.AnyAsync(x => x.Id != c.Id && x.IdentificacionFiscal == c.IdentificacionFiscal))
            throw new ReglaException("CLIENTE_DUPLICADO", "Ya existe un cliente con ese documento; revisa también los desactivados.").ConDetalle("IdentificacionFiscal", p.IdentificacionFiscal, "Cliente " + c.Nombre);
        if (id is null)
            db.Clientes.Add(c);
        auditoria.Registrar(id is null ? "CREAR" : "EDITAR", "Cliente", c.Id);
        return c;
    });
    public Task<bool> Estado(Guid id, bool activo) => unidad.Ejecutar(async () =>
    {
        var c = await db.Clientes.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Cliente no encontrado.", 404).ConDetalle("ClienteId", null, "Cliente seleccionado");
        if (!activo)
            await VerificarDependenciasAsync(id);
        if (activo
            && c.IdentificacionFiscal != ""
            && await db.Clientes.AnyAsync(x => x.Id != id && x.Activo && x.IdentificacionFiscal == c.IdentificacionFiscal))
            throw new ReglaException("CLIENTE_DUPLICADO", "Otra ficha activa usa esa identificación.").ConDetalle("IdentificacionFiscal", null, "Cliente " + c.Nombre);
        c.Activo = activo;
        auditoria.Registrar(activo ? "ACTIVAR" : "DESACTIVAR", "Cliente", id);
        return true;
    });
    /// <summary>
    /// Cliente: se borra si no tiene cotizaciones, pedidos, pagos ni cuenta de comprador. Con historial va a la papelera,
    /// queda inactivo y sus cuentas de comprador se deshabilitan y pierden la sesión. Se rechaza con pedidos o cotizaciones
    /// pendientes (las mismas reglas que para desactivarlo) o con saldo por cobrar.
    /// </summary>
    public Task<EliminacionRespuesta> Eliminar(Guid id, string? motivo) => unidad.Ejecutar(async () =>
    {
        var c = await db.Clientes.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Cliente no encontrado.", 404).ConDetalle("ClienteId", null, "Cliente seleccionado");
        ServicioEliminacion.Motivo(motivo);
        if (c.EliminadoEn is null)
        {
            await VerificarPendientesAsync(id, $"«{c.Nombre}»", "eliminarlo");
            var cargos = await (from x in db.Cargos join p in db.Pedidos on x.PedidoId equals p.Id
                                where !x.Anulado && p.ClienteId == id select new { x.Id, x.Importe }).ToListAsync();
            var ids = cargos.Select(x => x.Id).ToArray();
            var aplicado = (await (from a in db.AplicacionesPago join pg in db.Pagos on a.PagoId equals pg.Id
                                   where ids.Contains(a.CargoId) && !pg.Anulado select a.Importe).ToListAsync()).Sum();
            var saldo = cargos.Sum(x => x.Importe) - aplicado;
            if (saldo > 0)
                throw new ReglaException("CLIENTE_CON_SALDO",
                    $"«{c.Nombre}» debe Bs {saldo:N2}. Registra el cobro o anula los cargos antes de eliminarlo.",
                    409, new { campo = "id", valor = c.Nombre, motivo = "Tiene saldo por cobrar" });
        }
        var cuentas = await db.Usuarios.Include(u => u.Sesiones).Where(x => x.ClienteId == id).ToListAsync();
        var vinculos = ServicioEliminacion.Vinculos(
            (await db.Cotizaciones.AnyAsync(x => x.ClienteId == id), "cotizaciones"),
            (await db.Pedidos.AnyAsync(x => x.ClienteId == id), "pedidos"),
            (await db.Pagos.AnyAsync(x => x.ClienteId == id), "pagos"),
            (cuentas.Count > 0, "cuenta de comprador"));
        if (vinculos.Length > 0 && c.EliminadoEn is null)
        {
            c.Activo = false;
            foreach (var cuenta in cuentas)
            {
                cuenta.Estado = EstadoUsuario.DESHABILITADO;
                foreach (var sesion in cuenta.Sesiones.Where(x => !x.Revocada))
                    sesion.Revocada = true;
            }
        }
        return eliminacion.Eliminar(c, "Cliente", id, motivo, vinculos);
    });
    public async Task VerificarDependenciasAsync(Guid id)
    {
        await VerificarPendientesAsync(id, "el cliente", "desactivar");
        var nombre = await db.Clientes.Where(x => x.Id == id).Select(x => x.Nombre).FirstOrDefaultAsync() ?? "seleccionado";
        if (await db.Usuarios.AnyAsync(x => x.ClienteId == id && x.Estado != EstadoUsuario.DESHABILITADO))
            throw new ReglaException("CLIENTE_CON_CUENTA", "Deshabilita primero sus cuentas de acceso.").ConDetalle("Activo", null, "Cliente " + nombre);
    }
    /// <summary>Pedidos abiertos o cotizaciones pendientes: impiden desactivar o eliminar un cliente.</summary>
    private async Task VerificarPendientesAsync(Guid id, string quien, string accion)
    {
        var ahora = DateTime.UtcNow;
        // Un pedido entregado ya no está abierto: lo que se deba se revisa como saldo (CLIENTE_CON_SALDO).
        var pedidos = await db.Pedidos.Where(x => x.ClienteId == id
            && x.EstadoComercial != EstadoComercial.CANCELADO
            && x.EstadoComercial != EstadoComercial.CERRADO
            && !db.Entregas.Any(e => e.PedidoId == x.Id && e.Estado == EstadoEntrega.ENTREGADA)).Select(x => x.Codigo).ToArrayAsync();
        if (pedidos.Length > 0)
            throw new ReglaException("CLIENTE_CON_PEDIDOS",
                accion == "desactivar" ? "Resuelve los pedidos pendientes antes de desactivar."
                    : $"{quien} tiene pedidos abiertos ({string.Join(", ", pedidos.Take(5))}). Ciérralos o cancélalos antes de {accion}.",
                409, new { campo = "id", valor = pedidos[0], motivo = "Pedido abierto" }).ConDetalle("Activo", null, quien);
        if (await db.Cotizaciones.AnyAsync(x => x.ClienteId == id
            && x.Pedido == null
            && (x.Estado == EstadoCotizacion.BORRADOR || ((x.Estado == EstadoCotizacion.PRESENTADA || x.Estado == EstadoCotizacion.ACEPTADA) && x.VigenteHasta > ahora))))
            throw new ReglaException("CLIENTE_CON_COTIZACIONES",
                accion == "desactivar" ? "Resuelve las cotizaciones pendientes antes de desactivar."
                    : $"{quien} tiene cotizaciones pendientes. Recházalas o deja que venzan antes de {accion}.").ConDetalle("Activo", null, quien);
    }
}
