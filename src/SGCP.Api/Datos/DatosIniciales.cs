using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SGCP.Api.Dominio.Entidades;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Seguridad;
using SGCP.Api.Comun;
namespace SGCP.Api.Datos;

public static class DatosIniciales
{
    public static async Task Sembrar(SgcpContext db, IConfiguration config)
    {
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        foreach (var codigo in Permisos.Todos)
            if (!await db.Permisos.AnyAsync(x => x.Codigo == codigo))
                db.Permisos.Add(new Permiso
                {
                    Codigo = codigo,
                    Descripcion = codigo.Replace('.', ' '),
                    Modulo = codigo.Split('.')[0],
                    Accion = codigo.Split('.')[1]
                });
        await db.SaveChangesAsync();
        var permisos = await db.Permisos.ToListAsync();
        // Los permisos de cada rol se reasignan en cada arranque: una base ya creada también recibe los permisos nuevos
        // (por ejemplo registros.eliminar, que va a SUPERADMIN y PROPIETARIO porque reciben Permisos.Todos).
        Dictionary<string, string[]> roles = new()
        {
            // Repartir es atender las entregas asignadas a la propia cuenta (la app móvil): solo el responsable de entrega.
            ["SUPERADMIN"] = [.. Permisos.Todos.Where(x => x != "entregas.repartir")],
            ["PROPIETARIO"] = [.. Permisos.Todos.Where(x => x != "entregas.repartir")],
            ["ADMINISTRADOR"] = ["usuarios.consultar", "usuarios.administrar", "clientes.consultar", "clientes.administrar",
                "catalogo.consultar", "catalogo.administrar", "costos.consultar", "precios.consultar", "pedidos.consultar", "operacion.consultar",
                "produccion.consultar", "produccion.administrar", "inventario.consultar", "inventario.administrar",
                "frio.administrar", "entregas.administrar", "entregas.revisar", "entregas.atender", "reportes.consultar"],
            ["FINANZAS"] = [.. RolesSistema.Financieros, "clientes.consultar", "catalogo.consultar", "pedidos.consultar", "precios.consultar", "reportes.consultar"],
            ["VENTAS"] = ["clientes.consultar", "clientes.administrar", "catalogo.consultar", "costos.consultar",
                "precios.consultar", "cotizaciones.consultar", "cotizaciones.administrar", "cotizaciones.responder",
                "pedidos.consultar", "pedidos.administrar", "cargos.administrar", "pagos.administrar", "saldos.consultar",
                "reportes.consultar", "entregas.revisar", "entregas.atender", "fiscal.administrar"],
            ["PRODUCCION"] = ["operacion.consultar", "catalogo.consultar", "catalogo.administrar", "produccion.consultar", "produccion.administrar", "inventario.consultar", "reportes.consultar"],
            ["ALMACEN"] = ["operacion.consultar", "catalogo.consultar", "produccion.consultar", "inventario.consultar", "inventario.administrar", "frio.administrar", "reportes.consultar"],
            ["ENTREGA"] = ["entregas.repartir", "entregas.atender", "frio.administrar", "reportes.consultar"],
            ["COMPRADOR"] = ["catalogo.consultar", "precios.consultar", "cotizaciones.consultar", "cotizaciones.solicitar", "cotizaciones.responder", "pedidos.consultar", "reportes.consultar"]
        };
        foreach (var (nombre, codigos) in roles)
        {
            var rol = await db.Roles.Include(x => x.Permisos).SingleOrDefaultAsync(x => x.Nombre == nombre);
            if (rol is null)
            {
                rol = new Rol { Nombre = nombre, Descripcion = nombre };
                db.Roles.Add(rol);
            }
            rol.Permisos = permisos.Where(x => codigos.Contains(x.Codigo)).ToList();
        }
        await db.SaveChangesAsync();
        // Migración de datos idempotente: únicamente el admin inicial asciende a raíz.
        var anterior = await db.Roles.Include(r => r.Permisos).SingleOrDefaultAsync(r => r.Nombre == "ADMINISTRACION");
        if (anterior is { Activo: true })
        {
            var cuentas = await db.Usuarios.Include(u => u.Roles).Where(u => u.Roles.Any(r => r.Nombre == "ADMINISTRACION")).ToListAsync();
            var raiz = await db.Roles.SingleAsync(r => r.Nombre == "SUPERADMIN");
            var operador = await db.Roles.SingleAsync(r => r.Nombre == "ADMINISTRADOR");
            var inicial = cuentas.SingleOrDefault(u => u.Login == "admin" && u.Estado == EstadoUsuario.ACTIVO);
            if (inicial is null && !await db.Usuarios.AnyAsync(u => u.Estado == EstadoUsuario.ACTIVO && u.Roles.Any(r => r.Nombre == "SUPERADMIN")))
                throw new InvalidOperationException("No se encontró la cuenta admin activa para migrar. Revisa las cuentas antes de continuar.");
            foreach (var u in cuentas)
            {
                u.Roles.Remove(anterior);
                var destino = u == inicial ? raiz : operador;
                if (!u.Roles.Any(r => r.Id == destino.Id)) u.Roles.Add(destino);
                db.RegistrosAuditoria.Add(new RegistroAuditoria { UsuarioId = inicial?.Id ?? u.Id, Entidad = "Usuario", EntidadId = u.Id,
                    Operacion = "MIGRAR_ROL_" + destino.Nombre, Fecha = DateTime.UtcNow });
            }
            anterior.Activo = false;
            anterior.Permisos.Clear();
            foreach (var s in await db.Sesiones.Where(s => !s.Revocada).ToListAsync()) s.Revocada = true;
            await db.SaveChangesAsync();
        }
        if (!await db.Usuarios.AnyAsync())
        {
            var clave = config["DatosIniciales:ClaveAdministrador"];
            if (string.IsNullOrWhiteSpace(clave) || clave.Length < 10)
                throw new InvalidOperationException("Configura DatosIniciales:ClaveAdministrador con al menos 10 caracteres para crear la primera cuenta.");
            var admin = new Usuario
            {
                Nombre = "Administración",
                Login = "admin",
                Correo = config["DatosIniciales:CorreoAdministrador"] ?? "admin@sgcp.local",
                CreadoEn = DateTime.UtcNow,
                Roles = [await db.Roles.SingleAsync(x => x.Nombre == "SUPERADMIN")]
            };
            admin.HashClave = new PasswordHasher<Usuario>().HashPassword(admin, clave);
            db.Usuarios.Add(admin);
        }
        if (config.GetValue<bool>("DatosIniciales:Ejemplos") && !await db.ClasificacionesProducto.AnyAsync())
        {
            var datos = new[] { ("CLS-001", "Costilla", TipoProducto.CARNE_FRESCA),
                    ("CLS-002", "Lomo", TipoProducto.CARNE_FRESCA),
                    ("CLS-003", "Jamón elaborado", TipoProducto.DERIVADO),
                    ("CLS-004", "Sal de cura", TipoProducto.INSUMO) };
            foreach (var (codigo, nombre, familia) in datos)
            {
                var c = new ClasificacionProducto
                {
                    Codigo = codigo,
                    Nombre = nombre,
                    Familia = familia,
                    Descripcion = "Catálogo ilustrativo para la demostración"
                };
                db.ClasificacionesProducto.Add(c);
                if (familia != TipoProducto.INSUMO)
                    db.Productos.Add(new Producto
                    {
                        Codigo = codigo.Replace("CLS", "PRD"),
                        Nombre = nombre == "Jamón elaborado" ? nombre : nombre + " de cerdo",
                        Presentacion = "Pieza",
                        UnidadVenta = "kg",
                        ClasificacionProducto = c,
                        FechaAlta = DateTime.UtcNow
                    });
            }
        }
        await db.SaveChangesAsync();
        await TiposCliente(db);
        await CodigosSeguimiento(db);
        await CorregirCargosAnteriores(db);
        await CamarasDesdeUbicaciones(db);
        await tx.CommitAsync();
    }

    /// <summary>Sprint 6 · Los pedidos anteriores al seguimiento reciben su código al azar. Idempotente.</summary>
    private static async Task CodigosSeguimiento(SgcpContext db)
    {
        var sinCodigo = await db.Pedidos.Where(x => x.CodigoSeguimiento == null).ToListAsync();
        if (sinCodigo.Count == 0)
            return;
        var usados = (await db.Pedidos.Where(x => x.CodigoSeguimiento != null).Select(x => x.CodigoSeguimiento!).ToListAsync()).ToHashSet();
        foreach (var pedido in sinCodigo)
        {
            string codigo;
            do codigo = CodigoSeguimiento.Nuevo(); while (!usados.Add(codigo));
            pedido.CodigoSeguimiento = codigo;
        }
        if (sinCodigo.Count > 0)
            await db.SaveChangesAsync();
    }

    /// <summary>Catálogo de tipos de cliente: los que el sistema ofrecía fijos hasta el Sprint 6 y los que ya usan los clientes
    /// registrados. Idempotente: solo agrega los que faltan.</summary>
    private static async Task TiposCliente(SgcpContext db)
    {
        (string Nombre, string Descripcion)[] base_ =
        [
            ("Consumidor final", "Familias y personas que compran para su casa"),
            ("Restaurante", "Restaurantes y parrilladas"),
            ("Pensión", "Pensiones y comedores que sirven almuerzos"),
            ("Chicharronería", "Negocios de chicharrón y comida de cerdo"),
            ("Snack", "Snacks, puestos de comida rápida y salteñerías"),
            ("Carnicería", "Carnicerías y frigoríficos que revenden al público"),
            ("Revendedor", "Comerciantes de mercado que revenden por mayor"),
            ("Eventos y catering", "Fiestas, prestes y servicios de catering")
        ];
        var existentes = (await db.TiposCliente.Select(x => x.Nombre).ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var usados = await db.Clientes.Where(x => x.Tipo != "").Select(x => x.Tipo).Distinct().ToListAsync();
        foreach (var (nombre, descripcion) in base_.Concat(usados.Select(x => (x, ""))))
            if (existentes.Add(nombre))
                db.TiposCliente.Add(new TipoCliente { Nombre = nombre, Descripcion = descripcion, CreadoEn = DateTime.UtcNow });
        await db.SaveChangesAsync();
    }

    // Corrección de datos de los pedidos registrados antes de H-02 y M-06 (v5.1.22). Es idempotente: una
    // segunda pasada no encuentra nada que cambiar.
    //  · H-02: un pedido cancelado sin despachar dejaba sus cargos vigentes y seguía sumando al saldo del cliente.
    //    Se anulan con el mismo motivo que pone hoy la cancelación. Si el cargo tiene un pago aplicado no se toca:
    //    la cancelación actual también exige anular ese pago antes.
    //  · M-06: los cargos de producto decían solo «Producto del pedido PED-00X»; pasan a llevar el nombre del producto.
    private static async Task CorregirCargosAnteriores(SgcpContext db)
    {
        var cancelados = await db.Pedidos.Where(p => p.EstadoComercial == EstadoComercial.CANCELADO
                && !db.Entregas.Any(e => e.PedidoId == p.Id && e.Estado != EstadoEntrega.PREPARADA && e.Estado != EstadoEntrega.CANCELADA))
            .Select(p => new { p.Id, p.MotivoCancelacion }).ToListAsync();
        var motivos = cancelados.ToDictionary(p => p.Id, p => p.MotivoCancelacion);
        var idsCancelados = motivos.Keys.ToArray();
        var vigentes = await db.Cargos.Where(c => idsCancelados.Contains(c.PedidoId) && !c.Anulado
                && !db.AplicacionesPago.Any(a => a.CargoId == c.Id && a.SenaId == null && db.Pagos.Any(p => p.Id == a.PagoId && !p.Anulado)))
            .ToListAsync();
        foreach (var cargo in vigentes)
        {
            cargo.Anulado = true;
            cargo.MotivoAnulacion = "Pedido cancelado: " + motivos[cargo.PedidoId].Trim();
        }
        var genericos = await db.Cargos.Where(c => c.Tipo == TipoCargo.PRODUCTO && c.DetallePedidoId != null && c.Concepto.StartsWith("Producto del pedido "))
            .Join(db.DetallesPedido, c => c.DetallePedidoId, d => d.Id, (c, d) => new { Cargo = c, d.Producto.Nombre, d.Pedido.Codigo })
            .ToListAsync();
        foreach (var x in genericos)
            x.Cargo.Concepto = x.Nombre + " · pedido " + x.Codigo;
        // H-04: las primeras resoluciones guardaron el código del tipo («ACEPTAR: …»); se pasa a la frase legible.
        (string Codigo, string Frase)[] tipos = [("ACEPTAR: ", "Acepta lo entregado tal cual: "), ("DESCONTAR: ", "Descuento acordado: "), ("ANULAR_CARGO: ", "Se anula el cargo de un producto: ")];
        var resoluciones = await db.Entregas.Where(e => e.ResolucionComercial.StartsWith("ACEPTAR: ") || e.ResolucionComercial.StartsWith("DESCONTAR: ")
            || e.ResolucionComercial.StartsWith("ANULAR_CARGO: ")).ToListAsync();
        foreach (var e in resoluciones)
        {
            var t = tipos.First(t => e.ResolucionComercial.StartsWith(t.Codigo));
            e.ResolucionComercial = t.Frase + e.ResolucionComercial[t.Codigo.Length..];
        }
        await db.SaveChangesAsync();
    }

    // S-E (v5.2.2): antes de las cámaras, la ubicación de cada existencia era texto libre. Cada texto distinto pasa a ser
    // una cámara CAM-001, CAM-002… (REFRIGERACION, 1000 kg, 0 a 4 °C, con el texto como nombre) y se enlazan con ella
    // las existencias y los controles de frío que tenían ese texto. «Cámara 1» y «camara 1 » son la misma cámara.
    // Es idempotente: si la cámara ya existe (mismo nombre) solo se enlaza, y lo ya enlazado no se vuelve a tocar.
    private static async Task CamarasDesdeUbicaciones(SgcpContext db)
    {
        var textos = await db.Existencias.Where(e => e.CamaraId == null && e.Ubicacion != "").Select(e => e.Ubicacion).Distinct().ToListAsync();
        if (textos.Count == 0)
            return;
        var camaras = await db.Camaras.ToListAsync();
        var porClave = camaras.GroupBy(c => ClaveUbicacion(c.Nombre)).ToDictionary(g => g.Key, g => g.First());
        var numero = camaras.Select(c => c.Codigo.StartsWith("CAM-") && int.TryParse(c.Codigo[4..], out var n) ? n : 0).DefaultIfEmpty(0).Max();
        foreach (var texto in textos.OrderBy(t => t))
        {
            var clave = ClaveUbicacion(texto);
            if (clave.Length == 0 || porClave.ContainsKey(clave))
                continue;
            var camara = new Camara
            {
                Codigo = $"CAM-{++numero:000}",
                Nombre = texto.Trim().Length <= 80 ? texto.Trim() : texto.Trim()[..80],
                Tipo = TipoCamara.REFRIGERACION,
                CapacidadKg = 1000,
                TemperaturaMinima = 0,
                TemperaturaMaxima = 4,
                Activa = true
            };
            db.Camaras.Add(camara);
            porClave[clave] = camara;
        }
        foreach (var existencia in await db.Existencias.Where(e => e.CamaraId == null && e.Ubicacion != "").ToListAsync())
            if (porClave.TryGetValue(ClaveUbicacion(existencia.Ubicacion), out var camara))
                existencia.CamaraId = camara.Id;
        foreach (var control in await db.ControlesFrio.Where(c => c.CamaraId == null && c.Ubicacion != "").ToListAsync())
            if (porClave.TryGetValue(ClaveUbicacion(control.Ubicacion), out var camara))
                control.CamaraId = camara.Id;
        await db.SaveChangesAsync();
    }

    /// <summary>Clave para comparar ubicaciones escritas a mano: sin tildes, en minúsculas y con un solo espacio.</summary>
    public static string ClaveUbicacion(string texto)
    {
        var sinTildes = new string(texto.Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark).ToArray());
        return string.Join(' ', sinTildes.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}
