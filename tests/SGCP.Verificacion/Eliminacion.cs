using System.Net.Http.Json;
using System.Text.Json.Nodes;

/// <summary>
/// Eliminación de registros (v5.3.x): permiso registros.eliminar, motivo obligatorio, borrado físico sin vínculos,
/// borrado lógico con historial y rechazo cuando las reglas de negocio no lo permiten.
/// </summary>
public static class Eliminacion
{
    private static int numero;
    private static HttpClient http = null!;

    private static void Check(bool valor, string texto)
    {
        if (!valor) throw new Exception("FALLÓ ELIMINACIÓN: " + texto);
        Console.WriteLine($"OK ELIMINACIÓN {++numero} · {texto}");
    }

    private static async Task<(int Estado, JsonNode? Json)> Call(string metodo, string ruta, object? cuerpo = null)
    {
        using var req = new HttpRequestMessage(new HttpMethod(metodo), ruta);
        if (cuerpo is not null) req.Content = JsonContent.Create(cuerpo);
        using var res = await http.SendAsync(req);
        var contenido = await res.Content.ReadAsStringAsync();
        if ((int)res.StatusCode >= 500) throw new Exception($"{metodo} {ruta}: {contenido}");
        return ((int)res.StatusCode, string.IsNullOrWhiteSpace(contenido) ? null : JsonNode.Parse(contenido));
    }

    private static async Task<JsonNode> Ok(string metodo, string ruta, object? cuerpo = null)
    {
        var r = await Call(metodo, ruta, cuerpo);
        if (r.Estado >= 300) throw new Exception($"ELIMINACIÓN {metodo} {ruta}: {r.Estado} {r.Json}");
        return r.Json ?? new JsonObject();
    }

    private static void Token(string token) => http.DefaultRequestHeaders.Authorization = new("Bearer", token);
    private static string Id(JsonNode j) => j["id"]!.ToString();
    private static async Task<string> Login(string login, string clave) => (await Ok("POST", "auth/login", new { login, clave }))["token"]!.ToString();
    private static string admin = "";
    /// <summary>Sesión de admin abierta por esta verificación; la reutiliza PesoPorAnimal para no sumar otro login (límite de 40 por minuto).</summary>
    public static string TokenAdmin => admin;
    private static async Task<(int Estado, JsonNode? Json)> Borrar(string ruta, string? motivo = "Prueba del verificador") =>
        await Call("DELETE", ruta + (motivo is null ? "" : "?motivo=" + Uri.EscapeDataString(motivo)));
    private static async Task<string> Modo(string ruta, string? motivo = "Prueba del verificador")
    {
        var r = await Borrar(ruta, motivo);
        if (r.Estado != 200) throw new Exception($"ELIMINACIÓN DELETE {ruta}: {r.Estado} {r.Json}");
        return r.Json!["modo"]!.ToString();
    }
    private static async Task<string> Rechazo(string ruta)
    {
        var r = await Borrar(ruta);
        return r.Estado == 409 ? r.Json!["codigo"]!.ToString() : $"estado {r.Estado}";
    }
    private static async Task<bool> EnListado(string ruta, string id) =>
        (await Ok("GET", ruta))["elementos"]!.AsArray().Any(x => x!["id"]!.ToString() == id);
    private static string repartidor = "";
    private static async Task<string> Transporte(string codigo) => Id(await Ok("POST", "transportes",
        new { codigo, modalidad = "PROPIO", transportista = "Prueba", contacto = "70000013", placa = codigo, descripcionVehiculo = "Furgón", conservacion = "Refrigerado" }));
    private static async Task<string> Ruta(string transporte, string zona) => Id(await Ok("POST", "rutas",
        new { transporteId = transporte, responsableId = repartidor, fecha = DateTime.UtcNow.AddDays(1), zona }));
    private static async Task<string> Animal(string arete) => Id(await Ok("POST", "animales",
        new { identificacion = arete, procedencia = "Granja de prueba", proveedor = "Proveedor elim", pesoIngreso = 95.5m }));
    private static async Task<string> Control(string animal, string resultado, int minutosAtras) => Id(await Ok("POST", $"animales/{animal}/controles-sanitarios",
        new { resultado, observacion = resultado == "APROBADO" ? "Sin observaciones" : "Lesiones en la piel", fecha = DateTime.UtcNow.AddMinutes(-minutosAtras) }));
    private static async Task<string> Clasificacion(string codigo) =>
        Id(await Ok("POST", "clasificaciones", new { codigo, nombre = "Elim " + codigo, familia = "CARNE_FRESCA", descripcion = "" }));
    private static async Task<string> Producto(string codigo, string clasificacion, string unidad = "kg") =>
        Id(await Ok("POST", "productos", new { codigo, nombre = "Elim " + codigo, presentacion = "Prueba", unidadVenta = unidad, descripcion = "", clasificacionProductoId = clasificacion }));

    public static async Task Ejecutar(HttpClient cliente)
    {
        http = cliente;
        numero = 0;
        admin = await Login("admin", "Prueba-local-2026!");
        Token(admin);

        var roles = (await Ok("GET", "roles")).AsArray();
        bool Puede(string rol) => roles.Single(x => x!["nombre"]!.ToString() == rol)!["permisos"]!.AsArray().Any(p => p!.ToString() == "registros.eliminar");
        Check(Puede("SUPERADMIN") && Puede("PROPIETARIO"), "Superadministrador y propietario tienen registros.eliminar");
        Check(new[] { "ADMINISTRADOR", "VENTAS", "FINANZAS", "PRODUCCION", "ALMACEN", "ENTREGA", "COMPRADOR" }.All(r => !Puede(r)),
            "Ningún otro perfil puede eliminar");
        Check((await Ok("GET", "auth/yo"))["permisos"]!.AsArray().Any(p => p!.ToString() == "registros.eliminar"),
            "La sesión del superadministrador lleva el permiso");

        await Clasificaciones();
        await Productos();
        await Precios();
        await Clientes();
        await Usuarios();
        await Transportes();
        await Rutas();
        await Animales();
        await ControlesSanitarios();
        await Ordenes();
        await Lotes();
        await Pesajes();
        await Entradas();
        await Reservas();
        await ControlesFrio();
        await Incidencias();
        await Cotizaciones();
        await Pedidos();
        await Cargos();
        await Pagos();
        await Senas();
        await Seguimientos();
        await Entregas();
        await Papelera();
        Console.WriteLine($"RESULTADO ELIMINACIÓN: {numero} comprobaciones correctas.");
    }

    private static async Task Clasificaciones()
    {
        var vacia = await Clasificacion("ELCLS1");
        await Ok("POST", "auth/registro-comprador", new { nombre = "Comprador elim", login = "comprador.elim", correo = "comprador.elim@prueba.local", clave = "Comprador-Elim-2026!", telefono = "70000009" });
        Token(await Login("comprador.elim", "Comprador-Elim-2026!"));
        Check((await Borrar($"clasificaciones/{vacia}")).Estado == 403, "Sin registros.eliminar el DELETE responde 403");
        Token(admin);
        var sinMotivo = await Borrar($"clasificaciones/{vacia}", null);
        Check(sinMotivo.Estado == 400 && sinMotivo.Json!["codigo"]!.ToString() == "MOTIVO_REQUERIDO", "Sin motivo responde 400 MOTIVO_REQUERIDO");
        Check(await Modo($"clasificaciones/{vacia}") == "FISICO" && (await Call("GET", $"clasificaciones/{vacia}")).Estado == 404,
            "Clasificación sin productos: borrado físico");
        var conProducto = await Clasificacion("ELCLS2");
        await Producto("ELPRD1", conProducto);
        var r = await Borrar($"clasificaciones/{conProducto}");
        Check(r.Estado == 409 && r.Json!["codigo"]!.ToString() == "CLASIFICACION_CON_PRODUCTOS" && r.Json["mensaje"]!.ToString().Contains("Elim ELPRD1"),
            "Clasificación con productos vigentes: CLASIFICACION_CON_PRODUCTOS con sus nombres");
        var auditoria = (await Ok("GET", "auditoria?accion=ELIMINAR_FISICO&modulo=ClasificacionProducto"))["elementos"]!.AsArray();
        Check(auditoria.Any(x => x!["entidadId"]!.ToString() == vacia && x["operacion"]!.ToString().EndsWith("Prueba del verificador")),
            "La auditoría guarda el modo y el motivo");
    }

    private static async Task Productos()
    {
        var clasificacion = await Clasificacion("ELCLS3");
        var nuevo = await Producto("ELPRD2", clasificacion);
        Check(await Modo($"productos/{nuevo}") == "FISICO" && (await Call("GET", $"productos/{nuevo}")).Estado == 404,
            "Producto sin uso: borrado físico");
        var conPrecio = await Producto("ELPRD3", clasificacion);
        await Ok("POST", $"productos/{conPrecio}/precios", new { costoReferencia = 20, precioVenta = 30, vigenteDesde = DateTime.UtcNow.AddMinutes(-5) });
        var r = await Borrar($"productos/{conPrecio}");
        Check(r.Estado == 200 && r.Json!["modo"]!.ToString() == "LOGICO" && r.Json["vinculos"]!.AsArray().Any(v => v!.ToString() == "precios"),
            "Producto con precios: a la papelera, con el vínculo «precios»");
        Check(!await EnListado("productos?busqueda=ELPRD3", conPrecio) && (await Ok("GET", $"productos/{conPrecio}"))["activo"]!.GetValue<bool>() == false,
            "El producto eliminado sale del listado, pero su ficha sigue disponible para el historial");
        Check((await Call("POST", $"productos/{conPrecio}/estado", new { activo = true })).Json?["codigo"]?.ToString() == "REGISTRO_ELIMINADO",
            "Un producto en la papelera no se puede reactivar");
        Check(await Rechazo($"productos/{conPrecio}") == "REGISTRO_ELIMINADO", "Eliminar dos veces responde REGISTRO_ELIMINADO");
        Check(await Modo($"clasificaciones/{clasificacion}") == "LOGICO",
            "Clasificación cuyos productos están todos eliminados: a la papelera");
        var enPedido = (await Ok("GET", "productos?busqueda=CU05PRD"))["elementos"]!.AsArray().Single()!;
        var rp = await Borrar($"productos/{Id(enPedido)}");
        Check(rp.Estado == 409 && rp.Json!["codigo"]!.ToString() == "PRODUCTO_CON_PEDIDOS" && rp.Json["mensaje"]!.ToString().Contains("CU05PRD"),
            "Producto en un pedido abierto: PRODUCTO_CON_PEDIDOS con su nombre y el pedido");
    }

    private static async Task Precios()
    {
        var producto = await Producto("ELPRD4", await Clasificacion("ELCLS4"));
        async Task<string> Abrir(double horas) => Id(await Ok("POST", $"productos/{producto}/precios",
            new { costoReferencia = 20, precioVenta = 30, vigenteDesde = DateTime.UtcNow.AddHours(horas) }));
        var pasado = await Abrir(-2);
        var actual = await Abrir(-1);
        var futuro = await Abrir(24);
        Check(await Modo($"precios/{futuro}") == "FISICO", "Precio que todavía no empezó: borrado físico");
        var lista = (await Ok("GET", $"productos/{producto}/precios")).AsArray();
        Check(lista.Single(x => x!["id"]!.ToString() == actual)!["vigenteHasta"] is null, "Al borrar la vigencia futura, la actual vuelve a quedar abierta");
        var r = await Borrar($"precios/{actual}");
        Check(r.Estado == 409 && r.Json!["codigo"]!.ToString() == "PRECIO_VIGENTE_UNICO" && r.Json["mensaje"]!.ToString().Contains("Elim ELPRD4"),
            "El precio vigente no se elimina: PRECIO_VIGENTE_UNICO con el producto");
        Check(await Modo($"precios/{pasado}") == "LOGICO", "Precio que ya rigió: a la papelera");
        lista = (await Ok("GET", $"productos/{producto}/precios")).AsArray();
        Check(lista.Count == 1 && lista[0]!["id"]!.ToString() == actual, "El historial de precios ya no muestra los eliminados");
    }

    private static async Task Clientes()
    {
        object Ficha(string nombre) => new { nombre, tipo = "Restaurante", telefono = "70000010", direccion = "", identificacionFiscal = "", tipoDocumento = "SIN_ESPECIFICAR", condicionHabitual = "CONTADO", observaciones = "" };
        var nuevo = Id(await Ok("POST", "clientes", Ficha("Cliente elim nuevo")));
        Check(await Modo($"clientes/{nuevo}") == "FISICO", "Cliente sin historial: borrado físico");
        await Ok("POST", "auth/registro-comprador", new { nombre = "Comprador papelera", login = "comprador.papelera", correo = "comprador.papelera@prueba.local", clave = "Comprador-Elim-2026!", telefono = "70000011" });
        var sesion = await Ok("POST", "auth/login", new { login = "comprador.papelera", clave = "Comprador-Elim-2026!" });
        var conCuenta = sesion["usuario"]!["clienteId"]!.ToString();
        var r = await Borrar($"clientes/{conCuenta}");
        Check(r.Estado == 200 && r.Json!["modo"]!.ToString() == "LOGICO" && r.Json["vinculos"]!.AsArray().Any(v => v!.ToString() == "cuenta de comprador"),
            "Cliente con cuenta de comprador: a la papelera");
        Check(!await EnListado("clientes?busqueda=Comprador%20papelera", conCuenta), "El cliente eliminado sale del listado");
        Check((await Call("POST", "auth/login", new { login = "comprador.papelera", clave = "Comprador-Elim-2026!" })).Estado is 401 or 403,
            "Su cuenta de comprador queda deshabilitada");
        Token(sesion["token"]!.ToString());
        Check((await Call("GET", "auth/yo")).Estado == 401, "Y la sesión abierta se cierra");
        Token(admin);
        var conPedido = (await Ok("POST", "auth/login", new { login = "comprador.cu05", clave = "Comprador-CU08-2026!" }))["usuario"]!["clienteId"]!.ToString();
        Token(admin);
        var rp = await Borrar($"clientes/{conPedido}");
        Check(rp.Estado == 409 && rp.Json!["codigo"]!.ToString() is "CLIENTE_CON_PEDIDOS" or "CLIENTE_CON_SALDO",
            "Cliente con pedidos abiertos: se rechaza y dice qué resolver");
    }

    private static async Task Usuarios()
    {
        var almacen = Id((await Ok("GET", "roles")).AsArray().Single(x => x!["nombre"]!.ToString() == "ALMACEN")!);
        async Task<string> Cuenta(string login) => Id(await Ok("POST", "usuarios",
            new { nombre = "Cuenta " + login, login, correo = login + "@prueba.local", telefono = "70000012", clave = "Almacen-Elim-2026!", roles = new[] { almacen } }));
        var nueva = await Cuenta("almacen.elim1");
        Check(await Modo($"usuarios/{nueva}") == "FISICO", "Cuenta que nunca inició sesión: borrado físico");
        var usada = await Cuenta("almacen.elim2");
        var token = await Login("almacen.elim2", "Almacen-Elim-2026!");
        var r = await Borrar($"usuarios/{usada}");
        Check(r.Estado == 200 && r.Json!["modo"]!.ToString() == "LOGICO" && r.Json["vinculos"]!.AsArray().Any(v => v!.ToString() == "inicios de sesión"),
            "Cuenta que ya inició sesión: a la papelera");
        Check(!await EnListado("usuarios?busqueda=almacen.elim2", usada), "La cuenta eliminada sale del listado");
        Check((await Call("POST", "auth/login", new { login = "almacen.elim2", clave = "Almacen-Elim-2026!" })).Estado is 401 or 403,
            "La cuenta eliminada ya no puede entrar");
        Token(token);
        Check((await Call("GET", "auth/yo")).Estado == 401, "Y su sesión abierta se cierra");
        Token(admin);
        var yo = Id(await Ok("GET", "auth/yo"));
        Check(await Rechazo($"usuarios/{yo}") == "USUARIO_PROPIO", "Nadie elimina su propia cuenta: USUARIO_PROPIO");
    }

    private static async Task Transportes()
    {
        var entrega = Id((await Ok("GET", "roles")).AsArray().Single(x => x!["nombre"]!.ToString() == "ENTREGA")!);
        repartidor = Id(await Ok("POST", "usuarios", new { nombre = "Repartidor elim", login = "reparto.elim", correo = "reparto.elim@prueba.local", telefono = "70000014", clave = "Reparto-Elim-2026!", roles = new[] { entrega } }));
        var libre = await Transporte("ELTRA1");
        Check(await Modo($"transportes/{libre}") == "FISICO", "Transporte sin rutas: borrado físico");
        var usado = await Transporte("ELTRA2");
        await Ruta(usado, "Zona elim 1");
        var r = await Borrar($"transportes/{usado}");
        Check(r.Estado == 200 && r.Json!["modo"]!.ToString() == "LOGICO" && r.Json["vinculos"]!.AsArray().Any(v => v!.ToString() == "rutas"),
            "Transporte con rutas: a la papelera");
        Check(!(await Ok("GET", "transportes?tamanoPagina=100"))["elementos"]!.AsArray().Any(x => x!["id"]!.ToString() == usado),
            "El transporte eliminado sale del listado");
        Check((await Call("POST", "rutas", new { transporteId = usado, responsableId = repartidor, fecha = DateTime.UtcNow.AddDays(1), zona = "Otra" })).Json?["codigo"]?.ToString() == "TRANSPORTE_INACTIVO",
            "Una ruta nueva no puede usar un transporte eliminado");
    }

    private static async Task Rutas()
    {
        var ruta = await Ruta(await Transporte("ELTRA3"), "Zona elim 2");
        Check((await Ok("GET", "rutas?tamanoPagina=100"))["elementos"]!.AsArray().Any(x => x!["id"]!.ToString() == ruta), "La ruta nueva aparece en el listado");
        Check(await Modo($"rutas/{ruta}") == "FISICO", "Ruta sin entregas: borrado físico");
        Check(!(await Ok("GET", "rutas?tamanoPagina=100"))["elementos"]!.AsArray().Any(x => x!["id"]!.ToString() == ruta), "Y sale del listado");
        Check((await Borrar($"rutas/{Guid.NewGuid()}")).Estado == 404, "Eliminar una ruta que no existe responde 404");
    }

    private static async Task Animales()
    {
        var nuevo = await Animal("ELANI-1");
        Check(await Modo($"animales/{nuevo}") == "FISICO", "Animal sin controles: borrado físico");
        var controlado = await Animal("ELANI-2");
        await Control(controlado, "APROBADO", 30);
        var r = await Borrar($"animales/{controlado}");
        Check(r.Estado == 200 && r.Json!["modo"]!.ToString() == "LOGICO" && r.Json["vinculos"]!.AsArray().Any(v => v!.ToString() == "controles sanitarios"),
            "Animal con controles sanitarios: a la papelera");
        Check(!(await Ok("GET", "animales?busqueda=ELANI-2"))["elementos"]!.AsArray().Any(), "El animal eliminado sale del listado");
        Check((await Call("POST", "ordenes-produccion", new { tipo = "FAENEO", animalId = controlado, inicioPrevisto = DateTime.UtcNow.AddHours(1), finPrevisto = DateTime.UtcNow.AddHours(3) })).Json?["codigo"]?.ToString() == "ANIMAL_RECHAZADO",
            "Una orden nueva no puede usar un animal eliminado");
        var enOrden = await Animal("ELANI-3");
        await Control(enOrden, "APROBADO", 30);
        await Ok("POST", "ordenes-produccion", new { tipo = "FAENEO", animalId = enOrden, inicioPrevisto = DateTime.UtcNow.AddHours(1), finPrevisto = DateTime.UtcNow.AddHours(3) });
        var rp = await Borrar($"animales/{enOrden}");
        Check(rp.Estado == 409 && rp.Json!["codigo"]!.ToString() == "ANIMAL_EN_PRODUCCION" && rp.Json["mensaje"]!.ToString().Contains("ELANI-3"),
            "Animal con una orden planificada: ANIMAL_EN_PRODUCCION con su arete");
    }

    private static async Task ControlesSanitarios()
    {
        var animal = await Animal("ELANI-4");
        var primero = await Control(animal, "APROBADO", 60);
        var ultimo = await Control(animal, "RECHAZADO", 30);
        async Task<string> Estado() => (await Ok("GET", "animales?busqueda=ELANI-4"))["elementos"]!.AsArray().Single()!["estado"]!.ToString();
        Check(await Rechazo($"animales/{animal}/controles-sanitarios/{primero}") == "CONTROL_SANITARIO_CON_HISTORIAL",
            "Un control que no es el último se conserva: CONTROL_SANITARIO_CON_HISTORIAL");
        Check(await Rechazo($"animales/{animal}/controles-sanitarios/{ultimo}") == "CONTROL_SANITARIO_CON_HISTORIAL",
            "Un rechazo que abrió una incidencia se conserva");
        var otro = await Animal("ELANI-5");
        var aprobado = await Control(otro, "APROBADO", 60);
        var segundo = await Control(otro, "APROBADO", 30);
        Check(await Modo($"animales/{otro}/controles-sanitarios/{segundo}") == "FISICO", "El último control de un animal sin órdenes: borrado físico");
        Check((await Ok("GET", $"animales/{otro}/controles-sanitarios")).AsArray().Count == 1, "El control borrado ya no aparece en el historial del animal");
        await Modo($"animales/{otro}/controles-sanitarios/{aprobado}");
        Check((await Ok("GET", "animales?busqueda=ELANI-5"))["elementos"]!.AsArray().Single()!["estado"]!.ToString() == "PENDIENTE",
            "Sin controles, el animal vuelve a PENDIENTE");
        Check(await Estado() == "BLOQUEADO", "El animal con el rechazo conservado sigue bloqueado");
    }

    private static async Task<string> Orden(string tipo, string? animal, string? producto = null) => Id(await Ok("POST", "ordenes-produccion", new
    {
        tipo, animalId = animal, inicioPrevisto = DateTime.UtcNow, finPrevisto = DateTime.UtcNow.AddHours(4), observacion = "Prueba elim",
        previsiones = producto is null ? null : new[] { new { productoId = producto, cantidadEstimada = 12.5m, unidad = "kg" } }
    }));

    private static async Task Ordenes()
    {
        var producto = await Producto("ELPRD9", await Clasificacion("ELCLS9"));
        var animal = await Animal("ELANI-6");
        await Control(animal, "APROBADO", 30);
        var planificada = await Orden("FAENEO", animal, producto);
        Check((await Ok("GET", $"ordenes-produccion/{planificada}"))["previsiones"]!.AsArray().Count == 1, "La orden planificada tiene su previsión");
        Check(await Modo($"ordenes-produccion/{planificada}") == "FISICO" && (await Call("GET", $"ordenes-produccion/{planificada}")).Estado == 404,
            "Orden planificada: borrado físico, junto con sus previsiones");
        var enProceso = await Orden("FABRICACION", null);
        await Ok("POST", $"ordenes-produccion/{enProceso}/iniciar");
        var r = await Borrar($"ordenes-produccion/{enProceso}");
        Check(r.Estado == 409 && r.Json!["codigo"]!.ToString() == "ORDEN_EN_PROCESO" && r.Json["mensaje"]!.ToString().Contains("OP-"),
            "Orden en proceso: ORDEN_EN_PROCESO con su código");
        await Ok("POST", $"ordenes-produccion/{enProceso}/anular", new { motivo = "Se programó por error" });
        Check(await Modo($"ordenes-produccion/{enProceso}") == "FISICO", "Orden anulada sin consumos ni resultados: borrado físico");
        var confirmada = await Orden("FAENEO", animal);
        await Ok("POST", $"ordenes-produccion/{confirmada}/iniciar");
        await Ok("POST", $"ordenes-produccion/{confirmada}/confirmar", new
        {
            resultados = new[] { new { productoId = producto, codigoLote = "ELLOT-OP", vencimiento = DateTime.UtcNow.AddDays(10) } }
        });
        var rc = await Borrar($"ordenes-produccion/{confirmada}");
        Check(rc.Estado == 200 && rc.Json!["modo"]!.ToString() == "LOGICO" && rc.Json["vinculos"]!.AsArray().Any(v => v!.ToString() == "lotes"),
            "Orden confirmada: a la papelera, con el vínculo «lotes»");
        Check(!await EnListado("ordenes-produccion?tamanoPagina=100", confirmada) && (await Call("GET", $"ordenes-produccion/{confirmada}")).Estado == 200,
            "La orden eliminada sale del listado, pero su detalle sigue disponible para la trazabilidad del lote");
    }

    private static string productoAlmacen = "";
    private static async Task<string> LoteExterno(string codigo) => Id(await Ok("POST", "lotes/externos", new
    {
        productoId = productoAlmacen, codigo, referencia = "GUIA-" + codigo, procedencia = "Proveedor elim",
        fechaProduccion = DateTime.UtcNow.AddDays(-1), vencimiento = DateTime.UtcNow.AddDays(8)
    }));
    private static async Task<string> Pesar(string lote, decimal bruto = 10.5m) =>
        Id(await Ok("POST", "pesajes", new { loteId = lote, pesoBruto = bruto, tara = 0.5m, unidad = "kg" }));
    private static async Task<string> Entrar(string pesaje) => Id(await Ok("POST", "entradas-inventario", new { pesajeId = pesaje, camaraId = await CamarasDePrueba.Id(http, "Cámara elim") }));

    private static async Task Lotes()
    {
        productoAlmacen = await Producto("ELPRD10", await Clasificacion("ELCLS10"));
        var nuevo = await LoteExterno("ELLOT-1");
        Check(await EnListado("lotes?tamanoPagina=100", nuevo), "El lote nuevo aparece en el listado");
        Check(await Modo($"lotes/{nuevo}") == "FISICO" && !await EnListado("lotes?tamanoPagina=100", nuevo), "Lote sin pesaje ni existencia: borrado físico");
        var conStock = await LoteExterno("ELLOT-2");
        var entrada = await Entrar(await Pesar(conStock));
        var r = await Borrar($"lotes/{conStock}");
        Check(r.Estado == 409 && r.Json!["codigo"]!.ToString() == "LOTE_CON_STOCK" && r.Json["mensaje"]!.ToString().Contains("ELLOT-2") && r.Json["mensaje"]!.ToString().Contains("10 kg"),
            "Lote con stock: LOTE_CON_STOCK con su código y los kg");
        await Ok("POST", $"entradas-inventario/{entrada}/anular", new { motivo = "Entrada de prueba" });
        var rl = await Borrar($"lotes/{conStock}");
        Check(rl.Estado == 200 && rl.Json!["modo"]!.ToString() == "LOGICO" && rl.Json["vinculos"]!.AsArray().Any(v => v!.ToString() == "existencias"),
            "Lote con existencia en cero: a la papelera, con el vínculo «existencias»");
        Check(!await EnListado("lotes?tamanoPagina=100", conStock) && !(await Ok("GET", "existencias?tamanoPagina=100"))["elementos"]!.AsArray().Any(x => x!["loteId"]!.ToString() == conStock),
            "El lote eliminado sale del listado de lotes y de existencias");
        Check((await Call("POST", "controles-frio", new { loteId = conStock, temperatura = 2m, evaluacion = "APTO", ubicacion = "Cámara elim", fecha = DateTime.UtcNow, observacion = "Lectura normal" })).Json?["codigo"]?.ToString() == "REGISTRO_ELIMINADO"
            && (await Call("POST", "pesajes", new { loteId = conStock, pesoBruto = 5m, tara = 0m, unidad = "kg" })).Json?["codigo"]?.ToString() == "REGISTRO_ELIMINADO",
            "Un lote en la papelera no recibe controles de frío ni pesajes nuevos: REGISTRO_ELIMINADO");
        var otro = await LoteExterno("ELLOT-4");
        await Modo($"lotes/{otro}");
        Check((await Call("POST", "pesajes", new { loteId = otro, pesoBruto = 5m, tara = 0m, unidad = "kg" })).Estado == 404,
            "Un lote borrado ya no se puede pesar");
    }

    private static async Task Pesajes()
    {
        var lote = await LoteExterno("ELLOT-5");
        var pesaje = await Pesar(lote, 8.5m);
        Check(await EnListado($"pesajes?loteId={lote}", pesaje), "El pesaje aparece en el listado del lote");
        Check(await Modo($"pesajes/{pesaje}") == "FISICO" && !await EnListado($"pesajes?loteId={lote}", pesaje), "Pesaje sin entrada de inventario: borrado físico");
        var otraVez = await Pesar(lote, 9.5m);
        Check(otraVez != pesaje, "El lote se puede volver a pesar después de borrar el pesaje");
        var entrada = await Entrar(otraVez);
        var r = await Borrar($"pesajes/{otraVez}");
        Check(r.Estado == 409 && r.Json!["codigo"]!.ToString() == "PESAJE_CON_ENTRADA" && r.Json["mensaje"]!.ToString().Contains("ELLOT-5"),
            "Pesaje con entrada vigente: PESAJE_CON_ENTRADA con el lote");
        await Ok("POST", $"entradas-inventario/{entrada}/anular", new { motivo = "Entrada de prueba" });
        var rl = await Borrar($"pesajes/{otraVez}");
        Check(rl.Estado == 200 && rl.Json!["modo"]!.ToString() == "LOGICO" && !await EnListado($"pesajes?loteId={lote}", otraVez),
            "Pesaje con su entrada anulada: a la papelera y fuera del listado");
    }

    private static async Task<JsonNode> Existencia(string lote) =>
        (await Ok("GET", $"existencias?productoId={productoAlmacen}&tamanoPagina=100"))["elementos"]!.AsArray().Single(x => x!["loteId"]!.ToString() == lote)!;

    private static async Task Entradas()
    {
        var lote = await LoteExterno("ELLOT-6");
        var vigente = await Entrar(await Pesar(lote, 6.5m));
        var r = await Borrar($"entradas-inventario/{vigente}", "Se registró en la cámara equivocada");
        Check(r.Estado == 200 && r.Json!["modo"]!.ToString() == "LOGICO" && (await Existencia(lote))["cantidadFisica"]!.GetValue<decimal>() == 0,
            "Entrada vigente: se anula (el stock vuelve a cero) y va a la papelera");
        Check(!await EnListado("entradas-inventario?tamanoPagina=100", vigente), "La entrada eliminada sale del listado");
        var otroLote = await LoteExterno("ELLOT-7");
        var anulada = await Entrar(await Pesar(otroLote, 4.5m));
        await Ok("POST", $"entradas-inventario/{anulada}/anular", new { motivo = "Entrada de prueba" });
        Check(await Modo($"entradas-inventario/{anulada}") == "LOGICO", "Entrada ya anulada: a la papelera");
        var usado = await LoteExterno("ELLOT-8");
        var enUso = await Entrar(await Pesar(usado, 5.5m));
        var orden = Id(await Ok("POST", "ordenes-produccion", new { tipo = "FABRICACION", inicioPrevisto = DateTime.UtcNow, finPrevisto = DateTime.UtcNow.AddHours(2), observacion = "Prueba elim" }));
        await Ok("POST", $"ordenes-produccion/{orden}/iniciar");
        await Ok("POST", $"ordenes-produccion/{orden}/consumos", new { existenciaId = Id(await Existencia(usado)), cantidad = 1m, referenciaUnica = Guid.NewGuid() });
        Check(await Rechazo($"entradas-inventario/{enUso}") == "ENTRADA_EN_USO", "Entrada con stock ya consumido: ENTRADA_EN_USO, como al anularla");
        Check(await EnListado("entradas-inventario?tamanoPagina=100", enUso), "La entrada rechazada sigue vigente en el listado");
    }

    private static int pedidos;
    private static string ultimaCotizacion = "";
    private static string ultimoPedido = "";
    /// <summary>Pedido confirmado a crédito, de un cliente nuevo, por la cantidad indicada del producto. Devuelve el pedido y su detalle.</summary>
    private static async Task<(string Pedido, string Detalle)> PedidoConfirmado(string producto, decimal cantidad)
    {
        var cliente = Id(await Ok("POST", "clientes", new { nombre = $"Cliente elim pedido {++pedidos}", tipo = "Restaurante", telefono = "70000015", direccion = "", identificacionFiscal = "", tipoDocumento = "SIN_ESPECIFICAR", condicionHabitual = "CONTADO", observaciones = "" }));
        var cotizacion = Id(await Ok("POST", "cotizaciones", new
        {
            clienteId = cliente, canal = "WHATSAPP", vigenteHasta = DateTime.UtcNow.AddHours(2),
            detalles = new[] { new { productoId = producto, cantidad, unidad = "kg", precioUnitario = 35 } }
        }));
        await Ok("POST", $"cotizaciones/{cotizacion}/presentar");
        await Ok("POST", $"cotizaciones/{cotizacion}/aceptar");
        ultimaCotizacion = cotizacion;
        var pedido = Id(await Ok("POST", "pedidos", new { cotizacionId = cotizacion, fechaComprometida = DateTime.UtcNow.AddDays(1), condicionPago = "CREDITO_ACORDADO" }));
        var detalle = Id((await Ok("GET", $"pedidos/{pedido}"))["detalles"]![0]!);
        // Sprint 6: la confirmación reserva sola. Estas pruebas reservan a mano un lote elegido, así que se libera la automática.
        await LiberarAutomaticas(detalle);
        return (pedido, detalle);
    }
    private static async Task LiberarAutomaticas(string detalle)
    {
        foreach (var r in (await Ok("GET", $"reservas?detallePedidoId={detalle}"))["elementos"]!.AsArray().Where(x => x!["estado"]!.ToString() == "ACTIVA"))
            await Ok("POST", $"reservas/{Id(r!)}/liberar", new { motivo = "Prueba: se reserva a mano el lote elegido" });
    }

    private static async Task<string> Reservar(string detalle, string existencia, decimal cantidad) =>
        Id(await Ok("POST", "reservas", new { detallePedidoId = detalle, existenciaId = existencia, cantidad }));

    private static async Task Reservas()
    {
        await Ok("POST", $"productos/{productoAlmacen}/precios", new { costoReferencia = 20, precioVenta = 35, vigenteDesde = DateTime.UtcNow.AddMinutes(-5) });
        var lote = await LoteExterno("ELLOT-9");
        await Entrar(await Pesar(lote, 10.5m));
        var existencia = Id(await Existencia(lote));
        var (_, detalle) = await PedidoConfirmado(productoAlmacen, 3);
        var activa = await Reservar(detalle, existencia, 3);
        Check((await Existencia(lote))["reservada"]!.GetValue<decimal>() == 3, "La reserva aparta 3 kg de la existencia");
        var r = await Borrar($"reservas/{activa}", "El cliente pidió otro corte");
        Check(r.Estado == 200 && r.Json!["modo"]!.ToString() == "LOGICO" && (await Existencia(lote))["reservada"]!.GetValue<decimal>() == 0,
            "Reserva activa: se libera (los kg vuelven a estar disponibles) y va a la papelera");
        Check(!await EnListado($"reservas?detallePedidoId={detalle}", activa), "La reserva eliminada sale del listado del pedido");
        var liberada = await Reservar(detalle, existencia, 3);
        await Ok("POST", $"reservas/{liberada}/liberar", new { motivo = "Prueba" });
        Check(await Modo($"reservas/{liberada}") == "LOGICO", "Reserva liberada: a la papelera");
        var (pedido, detalle2) = await PedidoConfirmado(productoAlmacen, 2);
        var despachada = await Reservar(detalle2, existencia, 2);
        var entrega = Id(await Ok("POST", "entregas", new { pedidoId = pedido, responsableId = repartidor, rutaId = (string?)null, modalidad = "RETIRO_LOCAL", fechaPrevista = DateTime.UtcNow.AddDays(1) }));
        var total = (await Ok("GET", $"saldos?pedidoId={pedido}"))["total"]!.GetValue<decimal>();
        await Ok("POST", $"pedidos/{pedido}/garantias", new { tipo = "CHEQUE", importe = 100000, descripcion = "Cheque de garantía de prueba" });
        await Ok("POST", $"pedidos/{pedido}/condiciones-pago", new { modalidad = "CREDITO_ACORDADO", importeAutorizado = total, vencimiento = DateTime.UtcNow.AddDays(10) });
        await Ok("POST", $"entregas/{entrega}/despachar");
        var rd = await Borrar($"reservas/{despachada}");
        Check(rd.Estado == 409 && rd.Json!["codigo"]!.ToString() == "RESERVA_DESPACHADA" && rd.Json["mensaje"]!.ToString().Contains("PED-"),
            "Reserva ya despachada: RESERVA_DESPACHADA con el pedido");
    }

    private static async Task<string> Frio(string lote, string evaluacion, decimal temperatura) => Id(await Ok("POST", "controles-frio",
        new { loteId = lote, temperatura, evaluacion, ubicacion = "Cámara elim", fecha = DateTime.UtcNow, observacion = evaluacion == "APTO" ? "Lectura normal" : "Cámara sin frío" }));

    private static async Task ControlesFrio()
    {
        var lote = await LoteExterno("ELLOT-10");
        var apto = await Frio(lote, "APTO", 2.5m);
        Check(await EnListado("controles-frio?tamanoPagina=100", apto), "El control de frío aparece en el listado");
        Check(await Modo($"controles-frio/{apto}") == "FISICO" && !await EnListado("controles-frio?tamanoPagina=100", apto), "Control apto, sin bloqueos: borrado físico");
        var rechazado = await Frio(lote, "RECHAZADO", 11m);
        var r = await Borrar($"controles-frio/{rechazado}");
        Check(r.Estado == 200 && r.Json!["modo"]!.ToString() == "LOGICO" && r.Json["vinculos"]!.AsArray().Any(v => v!.ToString() == "lotes bloqueados"),
            "Control rechazado que bloqueó el lote: a la papelera");
        Check((await Ok("GET", "lotes?tamanoPagina=100"))["elementos"]!.AsArray().Single(x => Id(x!) == lote)!["estado"]!.ToString() == "BLOQUEADO",
            "El lote sigue bloqueado aunque se elimine el control que lo bloqueó");
        Check((await Borrar($"controles-frio/{Guid.NewGuid()}")).Estado == 404, "Eliminar un control de frío que no existe responde 404");
    }

    private static async Task Incidencias()
    {
        var lote = await LoteExterno("ELLOT-11");
        await Ok("POST", $"lotes/{lote}/rechazar", new { motivo = "Olor extraño al abrir la caja" });
        var incidencia = Id((await Ok("GET", "incidencias?tamanoPagina=100"))["elementos"]!.AsArray().Single(x => x!["loteId"]?.ToString() == lote)!);
        var r = await Borrar($"incidencias/{incidencia}");
        Check(r.Estado == 409 && r.Json!["codigo"]!.ToString() == "INCIDENCIA_ABIERTA" && r.Json["mensaje"]!.ToString().Contains("Olor extraño"),
            "Incidencia abierta: INCIDENCIA_ABIERTA con su motivo");
        await Ok("POST", $"incidencias/{incidencia}/resolver", new { motivo = "Se devolvió al proveedor" });
        var rl = await Borrar($"incidencias/{incidencia}");
        Check(rl.Estado == 200 && rl.Json!["modo"]!.ToString() == "LOGICO" && rl.Json["vinculos"]!.AsArray().Any(v => v!.ToString() == "lote"),
            "Incidencia resuelta: a la papelera, con el vínculo «lote»");
        Check(!await EnListado("incidencias?tamanoPagina=100", incidencia), "La incidencia eliminada sale del listado");
        var auditoria = (await Ok("GET", "auditoria?accion=ELIMINAR_LOGICO&modulo=Incidencia"))["elementos"]!.AsArray();
        Check(auditoria.Any(x => x!["entidadId"]!.ToString() == incidencia && x["operacion"]!.ToString().Contains("(lote)")),
            "La auditoría guarda la eliminación lógica con su vínculo");
    }

    private static async Task<string> Cotizacion(string producto) => Id(await Ok("POST", "cotizaciones", new
    {
        clienteId = Id(await Ok("POST", "clientes", new { nombre = $"Cliente elim cotización {++pedidos}", tipo = "Restaurante", telefono = "70000016", direccion = "", identificacionFiscal = "", tipoDocumento = "SIN_ESPECIFICAR", condicionHabitual = "CONTADO", observaciones = "" })),
        canal = "WHATSAPP", vigenteHasta = DateTime.UtcNow.AddHours(2),
        detalles = new[] { new { productoId = producto, cantidad = 2, unidad = "kg", precioUnitario = 35 } }
    }));

    private static async Task Cotizaciones()
    {
        var borrador = await Cotizacion(productoAlmacen);
        Check(await EnListado("cotizaciones?tamanoPagina=100", borrador), "La cotización nueva aparece en el listado");
        Check(await Modo($"cotizaciones/{borrador}") == "FISICO" && (await Call("GET", $"cotizaciones/{borrador}")).Estado == 404,
            "Cotización en borrador: borrado físico, con sus productos");
        var rechazada = await Cotizacion(productoAlmacen);
        await Ok("POST", $"cotizaciones/{rechazada}/presentar");
        await Ok("POST", $"cotizaciones/{rechazada}/rechazar", new { motivo = "El cliente consiguió otro precio" });
        var r = await Borrar($"cotizaciones/{rechazada}");
        Check(r.Estado == 200 && r.Json!["modo"]!.ToString() == "LOGICO" && !await EnListado("cotizaciones?tamanoPagina=100", rechazada),
            "Cotización rechazada: a la papelera y fuera del listado");
        Check((await Call("POST", $"cotizaciones/{rechazada}/nueva-version", new { vigenteHasta = DateTime.UtcNow.AddHours(3) })).Json?["codigo"]?.ToString() == "REGISTRO_ELIMINADO",
            "De una cotización en la papelera no se hacen versiones nuevas");
        var (pedido, _) = await PedidoConfirmado(productoAlmacen, 1);
        var rp = await Borrar($"cotizaciones/{ultimaCotizacion}");
        Check(rp.Estado == 409 && rp.Json!["codigo"]!.ToString() == "COTIZACION_CON_PEDIDO" && rp.Json["mensaje"]!.ToString().Contains("PED-"),
            "Cotización con un pedido vigente: COTIZACION_CON_PEDIDO con el pedido");
        ultimoPedido = pedido;
    }

    private static async Task Pedidos()
    {
        var r = await Borrar($"pedidos/{ultimoPedido}");
        Check(r.Estado == 409 && r.Json!["codigo"]!.ToString() == "PEDIDO_ABIERTO" && r.Json["mensaje"]!.ToString().Contains("PED-"),
            "Pedido abierto: PEDIDO_ABIERTO con su código");
        await Ok("POST", $"pedidos/{ultimoPedido}/cancelar", new { motivo = "El cliente ya no lo necesita" });
        var rl = await Borrar($"pedidos/{ultimoPedido}");
        Check(rl.Estado == 200 && rl.Json!["modo"]!.ToString() == "LOGICO" && rl.Json["vinculos"]!.AsArray().Any(v => v!.ToString() == "cargos"),
            "Pedido cancelado: a la papelera, con el vínculo «cargos»");
        Check(!await EnListado("pedidos?tamanoPagina=100", ultimoPedido) && (await Call("GET", $"pedidos/{ultimoPedido}")).Estado == 200,
            "El pedido eliminado sale del listado, pero su detalle sigue disponible para la cobranza");
        var rc = await Borrar($"cotizaciones/{ultimaCotizacion}");
        Check(rc.Estado == 200 && rc.Json!["modo"]!.ToString() == "LOGICO" && rc.Json["vinculos"]!.AsArray().Any(v => v!.ToString() == "pedido"),
            "Con el pedido cancelado, su cotización ya se puede eliminar: a la papelera");
    }

    private static string pedidoCobro = "", clienteCobro = "";
    private static async Task<string> CargoServicio(string concepto, decimal importe) => Id(await Ok("POST", "cargos",
        new { pedidoId = pedidoCobro, concepto, importe, acuerdoServicio = "Acordado por teléfono", prestadoEn = DateTime.UtcNow.AddMinutes(-10) }));
    private static async Task<string> Pagar(string cargo, decimal importe) => Id(await Ok("POST", "pagos", new
    {
        clienteId = clienteCobro, referenciaUnica = "ELPAG-" + Guid.NewGuid().ToString("N")[..8], importe, fecha = DateTime.UtcNow.AddMinutes(-1),
        medio = "Efectivo", aplicaciones = new[] { new { cargoId = cargo, importe } }
    }));
    private static async Task<decimal> SaldoCobro() => (await Ok("GET", $"saldos?pedidoId={pedidoCobro}"))["total"]!.GetValue<decimal>();

    private static async Task Cargos()
    {
        (pedidoCobro, _) = await PedidoConfirmado(productoAlmacen, 2);
        clienteCobro = (await Ok("GET", $"pedidos/{pedidoCobro}"))["clienteId"]!.ToString();
        var antes = await SaldoCobro();
        var servicio = await CargoServicio("Despiece especial", 15);
        Check(await SaldoCobro() == antes + 15, "El cargo de servicio suma Bs 15 al saldo del pedido");
        var r = await Borrar($"cargos/{servicio}", "Se cobró por error");
        Check(r.Estado == 200 && r.Json!["modo"]!.ToString() == "LOGICO" && await SaldoCobro() == antes,
            "Cargo vigente sin pagos: se anula (el saldo vuelve) y va a la papelera");
        Check(!await EnListado($"cargos?pedidoId={pedidoCobro}", servicio), "El cargo eliminado sale del listado del pedido");
        var pagado = await CargoServicio("Entrega en horario especial", 10);
        await Pagar(pagado, 10);
        var rp = await Borrar($"cargos/{pagado}");
        Check(rp.Estado == 409 && rp.Json!["codigo"]!.ToString() == "CARGO_CON_PAGOS", "Cargo con pagos aplicados: CARGO_CON_PAGOS");
    }

    private static string senaCobro = "";
    private static async Task Pagos()
    {
        var cargo = await CargoServicio("Embalaje al vacío", 12);
        var antes = await SaldoCobro();
        var pago = await Pagar(cargo, 12);
        Check(await SaldoCobro() == antes - 12 && await EnListado($"pagos?clienteId={clienteCobro}", pago), "El pago baja el saldo y aparece en Cobranza");
        var r = await Borrar($"pagos/{pago}", "Se registró dos veces");
        Check(r.Estado == 200 && r.Json!["modo"]!.ToString() == "LOGICO" && r.Json["vinculos"]!.AsArray().Any(v => v!.ToString() == "aplicaciones a cargos") && await SaldoCobro() == antes,
            "Pago vigente: se anula (el saldo vuelve) y va a la papelera");
        Check(!await EnListado($"pagos?clienteId={clienteCobro}", pago), "El pago eliminado sale de Cobranza");
        var anulado = await Pagar(cargo, 5);
        await Ok("POST", $"pagos/{anulado}/anular", new { motivo = "Billete falso" });
        Check(await Modo($"pagos/{anulado}") == "LOGICO", "Pago ya anulado: a la papelera");
        senaCobro = Id(await Ok("POST", "senas", new { pedidoId = pedidoCobro, referenciaUnica = "ELSEN-1", importe = 10m, fecha = DateTime.UtcNow.AddMinutes(-1), medio = "QR" }));
        var pagoSena = (await Ok("GET", $"pagos?clienteId={clienteCobro}&tamanoPagina=100"))["elementos"]!.AsArray().Single(x => x!["referenciaUnica"]!.ToString() == "ELSEN-1")!;
        Check(await Rechazo($"pagos/{Id(pagoSena)}") == "SENA_REQUIERE_ACUERDO", "El pago de una seña no se elimina como pago: SENA_REQUIERE_ACUERDO");
    }

    private static async Task Senas()
    {
        var r = await Borrar($"senas/{senaCobro}");
        Check(r.Estado == 409 && r.Json!["codigo"]!.ToString() == "SENA_SIN_RESOLVER" && r.Json["mensaje"]!.ToString().Contains("ELSEN-1"),
            "Seña sin resolver: SENA_SIN_RESOLVER con su referencia");
        await Ok("POST", $"senas/{senaCobro}/resolver", new { motivo = "Se devolvió en efectivo al cliente" });
        var rl = await Borrar($"senas/{senaCobro}");
        Check(rl.Estado == 200 && rl.Json!["modo"]!.ToString() == "LOGICO" && !await EnListado($"senas?pedidoId={pedidoCobro}", senaCobro),
            "Seña resuelta: a la papelera y fuera del listado");
        Check(!(await Ok("GET", $"pagos?clienteId={clienteCobro}&tamanoPagina=100"))["elementos"]!.AsArray().Any(x => x!["referenciaUnica"]!.ToString() == "ELSEN-1"),
            "El pago de la seña eliminada ya no aparece en Cobranza");
    }

    private static async Task Seguimientos()
    {
        await Ok("POST", $"pedidos/{pedidoCobro}/garantias", new { tipo = "CHEQUE", importe = 100000, descripcion = "Cheque de garantía de prueba" });
        await Ok("POST", $"pedidos/{pedidoCobro}/condiciones-pago", new { modalidad = "CREDITO_ACORDADO", importeAutorizado = await SaldoCobro(), vencimiento = DateTime.UtcNow.AddDays(15) });
        var condicion = Id((await Ok("GET", $"pedidos/{pedidoCobro}/condiciones-pago")).AsArray()[0]!);
        async Task<string> Seguimiento() => Id(await Ok("POST", $"condiciones-pago/{condicion}/seguimientos", new { proximaFecha = DateTime.UtcNow.AddDays(5) }));
        var nuevo = await Seguimiento();
        Check(await EnListado("seguimientos-cobro?tamanoPagina=100", nuevo), "El seguimiento nuevo aparece en el listado");
        Check(await Modo($"seguimientos-cobro/{nuevo}") == "FISICO" && !await EnListado("seguimientos-cobro?tamanoPagina=100", nuevo),
            "Seguimiento sin gestiones: borrado físico");
        var gestionado = await Seguimiento();
        await Ok("POST", $"seguimientos-cobro/{gestionado}/gestion", new { resultado = "Pidió una semana más", proximaFecha = DateTime.UtcNow.AddDays(7) });
        Check(await Rechazo($"seguimientos-cobro/{gestionado}") == "SEGUIMIENTO_CON_GESTIONES", "Seguimiento abierto con gestiones: SEGUIMIENTO_CON_GESTIONES");
        foreach (var c in (await Ok("GET", $"saldos?pedidoId={pedidoCobro}"))["cargos"]!.AsArray().Where(c => c!["saldo"]!.GetValue<decimal>() > 0))
            await Pagar(c!["cargoId"]!.ToString(), c["saldo"]!.GetValue<decimal>());
        Check((await Ok("POST", $"seguimientos-cobro/{gestionado}/gestion", new { resultado = "Pagó todo" }))["estado"]!.ToString() == "CERRADO",
            "Con el saldo pagado, la gestión cierra el seguimiento");
        var rl = await Borrar($"seguimientos-cobro/{gestionado}");
        Check(rl.Estado == 200 && rl.Json!["modo"]!.ToString() == "LOGICO" && !await EnListado("seguimientos-cobro?tamanoPagina=100", gestionado),
            "Seguimiento cerrado con gestiones: a la papelera y fuera del listado");
    }

    private static async Task Entregas()
    {
        var lote = await LoteExterno("ELLOT-12");
        await Entrar(await Pesar(lote, 10.5m));
        var existencia = Id(await Existencia(lote));
        async Task<(string Pedido, string Entrega)> Preparada()
        {
            var (pedido, detalle) = await PedidoConfirmado(productoAlmacen, 2);
            await Reservar(detalle, existencia, 2);
            return (pedido, Id(await Ok("POST", "entregas", new { pedidoId = pedido, responsableId = repartidor, rutaId = (string?)null, modalidad = "RETIRO_LOCAL", fechaPrevista = DateTime.UtcNow.AddDays(1) })));
        }
        var (pedido, preparada) = await Preparada();
        Check(await EnListado("entregas?tamanoPagina=100", preparada), "La entrega preparada aparece en el listado");
        Check(await Modo($"entregas/{preparada}") == "FISICO" && !await EnListado("entregas?tamanoPagina=100", preparada),
            "Entrega preparada: borrado físico");
        var otraVez = Id(await Ok("POST", "entregas", new { pedidoId = pedido, responsableId = repartidor, rutaId = (string?)null, modalidad = "RETIRO_LOCAL", fechaPrevista = DateTime.UtcNow.AddDays(1) }));
        Check(otraVez != preparada, "El pedido queda sin entrega y se puede preparar otra vez, con sus reservas");
        var total = (await Ok("GET", $"saldos?pedidoId={pedido}"))["total"]!.GetValue<decimal>();
        await Ok("POST", $"pedidos/{pedido}/garantias", new { tipo = "CHEQUE", importe = 100000, descripcion = "Cheque de garantía de prueba" });
        await Ok("POST", $"pedidos/{pedido}/condiciones-pago", new { modalidad = "CREDITO_ACORDADO", importeAutorizado = total, vencimiento = DateTime.UtcNow.AddDays(10) });
        await Ok("POST", $"entregas/{otraVez}/despachar");
        var r = await Borrar($"entregas/{otraVez}");
        Check(r.Estado == 409 && r.Json!["codigo"]!.ToString() == "ENTREGA_EN_CURSO" && r.Json["mensaje"]!.ToString().Contains("PED-"),
            "Entrega despachada: ENTREGA_EN_CURSO con el pedido");
        var (cancelado, cancelada) = await Preparada();
        await Ok("POST", $"pedidos/{cancelado}/cancelar", new { motivo = "El cliente cerró su local" });
        var rl = await Borrar($"entregas/{cancelada}");
        Check(rl.Estado == 200 && rl.Json!["modo"]!.ToString() == "LOGICO" && !await EnListado("entregas?tamanoPagina=100", cancelada),
            "Entrega cancelada: a la papelera y fuera del listado");
    }

    private static async Task<JsonNode?> EnPapelera(string tipo, string busqueda) =>
        (await Ok("GET", $"papelera?tipo={tipo}&busqueda={Uri.EscapeDataString(busqueda)}&tamanoPagina=100"))["elementos"]!.AsArray().FirstOrDefault();

    private static Task<(int Estado, JsonNode? Json)> Restaurar(string tipo, string id, string? motivo = "Se eliminó por error") =>
        Call("POST", $"papelera/{tipo}/{id}/restaurar" + (motivo is null ? "" : "?motivo=" + Uri.EscapeDataString(motivo)));

    private static async Task Papelera()
    {
        var todo = await Ok("GET", "papelera?tamanoPagina=100");
        var tipos = todo["elementos"]!.AsArray().Select(x => x!["tipo"]!.ToString()).ToHashSet();
        Check(todo["totalRegistros"]!.GetValue<int>() > 0 && new[] { "Producto", "Animal", "Pago", "Cargo", "Pedido", "Entrega" }.All(tipos.Contains),
            "La papelera reúne los registros eliminados de todos los tipos");
        var animal = await EnPapelera("Animal", "ELANI-2");
        Check(animal is not null && animal["motivo"]!.ToString() == "Prueba del verificador" && animal["eliminadoPor"]!.ToString() != ""
            && animal["etiqueta"]!.ToString() == "Animal", "Cada elemento dice qué es, quién lo eliminó y por qué");
        Check((await Call("GET", "papelera?tipo=Factura")).Json?["codigo"]?.ToString() == "TIPO_INVALIDO", "Un tipo desconocido responde TIPO_INVALIDO");
        Token(await Login("comprador.elim", "Comprador-Elim-2026!"));
        Check((await Call("GET", "papelera")).Estado == 403, "Sin registros.eliminar la papelera responde 403");
        Token(admin);

        var repetido = await Call("POST", "animales", new { identificacion = "ELANI-2", procedencia = "Granja de prueba", proveedor = "Proveedor elim", pesoIngreso = 95.5m });
        Check(repetido.Estado == 409, "El arete de un animal en la papelera sigue reservado: no se registra otro igual");
        Check((await Restaurar("Animal", Id(animal!), null)).Json?["codigo"]?.ToString() == "MOTIVO_REQUERIDO", "Restaurar pide motivo");
        var ok = await Restaurar("Animal", Id(animal!));
        Check(ok.Estado == 200 && ok.Json!["aviso"]!.ToString().Contains("inactivo") && await EnPapelera("Animal", "ELANI-2") is null
            && (await Ok("GET", "animales?busqueda=ELANI-2"))["elementos"]!.AsArray().Any(x => Id(x!) == Id(animal!)),
            "Restaurado: sale de la papelera, vuelve al listado y avisa que quedó inactivo");
        Check((await Restaurar("Animal", Id(animal!))).Json?["codigo"]?.ToString() == "REGISTRO_VIGENTE", "Restaurar algo vigente responde REGISTRO_VIGENTE");
        var auditoria = (await Ok("GET", "auditoria?modulo=Animal"))["elementos"]!.AsArray();
        Check(auditoria.Any(x => x!["entidadId"]!.ToString() == Id(animal!) && x["operacion"]!.ToString() == "RESTAURAR: Se eliminó por error"),
            "La auditoría guarda la restauración con su motivo");

        var producto = (await EnPapelera("Producto", "ELPRD3"))!;
        var padre = await Restaurar("Producto", Id(producto));
        Check(padre.Estado == 409 && padre.Json!["codigo"]!.ToString() == "PADRE_ELIMINADO" && padre.Json["mensaje"]!.ToString().Contains("ELCLS3"),
            "Un producto cuya clasificación está en la papelera: PADRE_ELIMINADO con la clasificación");
        var clasificacion = Id((await EnPapelera("ClasificacionProducto", "ELCLS3"))!);
        await Ok("POST", $"papelera/ClasificacionProducto/{clasificacion}/restaurar?motivo=Se%20sigue%20usando");
        await Ok("POST", $"clasificaciones/{clasificacion}/estado", new { activo = true });
        Check((await Restaurar("Producto", Id(producto))).Estado == 200 && (await Call("POST", $"productos/{Id(producto)}/estado", new { activo = true })).Estado == 204
            && (await Ok("GET", $"productos/{Id(producto)}"))["activo"]!.GetValue<bool>(),
            "Restaurada y activada la clasificación, el producto se restaura y se puede volver a activar");

        var pago = (await Ok("GET", "papelera?tipo=Pago&tamanoPagina=100"))["elementos"]!.AsArray().First()!;
        var saldo = await SaldoCobro();
        var rp = await Restaurar("Pago", Id(pago));
        var listado = (await Ok("GET", $"pagos?clienteId={clienteCobro}&tamanoPagina=100"))["elementos"]!.AsArray().Single(x => Id(x!) == Id(pago))!;
        Check(rp.Estado == 200 && rp.Json!["aviso"]!.ToString().Contains("sigue anulado") && listado["anulado"]!.GetValue<bool>() && await SaldoCobro() == saldo,
            "Un pago restaurado vuelve a Cobranza pero sigue anulado: el saldo no cambia");
        var cargo = (await Ok("GET", "papelera?tipo=Cargo&tamanoPagina=100"))["elementos"]!.AsArray().First()!;
        var rc = await Restaurar("Cargo", Id(cargo));
        Check(rc.Estado == 200 && rc.Json!["aviso"]!.ToString().Contains("sigue anulado") && await SaldoCobro() == saldo,
            "Un cargo restaurado sigue anulado");
    }
}
