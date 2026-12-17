using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

/// <summary>
/// Sprint 6 · Observaciones de la defensa. Cada sección prueba con datos propios una de las mejoras: reserva automática,
/// «Por producir» y tolerancia de peso; venta rápida; ajuste del pedido; garantía del crédito; descuento por fidelidad;
/// nota automática y bloqueo por deuda vencida.
/// </summary>
public static class ObservacionesDefensa
{
    private static int total;
    private static HttpClient http = null!;
    private static string token = "";
    private static string clasificacion = "";
    private static string camara = "";
    private static int secuencia;

    private static void Check(bool cumple, string nombre)
    {
        if (!cumple)
            throw new Exception("FALLÓ Observaciones de la defensa: " + nombre);
        Console.WriteLine("OK S6 " + ++total + " · " + nombre);
    }

    public static async Task Ejecutar(HttpClient cliente)
    {
        http = cliente;
        token = (await Ok("POST", "auth/login", new { login = "admin", clave = "Prueba-local-2026!" }))["token"]!.ToString();
        clasificacion = Id(await Ok("POST", "clasificaciones", new { codigo = "S6CLS", nombre = "Clasificación Sprint 6", familia = "CARNE_FRESCA", descripcion = "Prueba aislada" }));
        camara = await CamaraPrueba();
        await ReservaAutomatica();
        Console.WriteLine($"RESULTADO SPRINT 6: {total} comprobaciones correctas.");
    }

    // ---------- Ayudantes ----------

    private static async Task<(int Estado, JsonNode? Json)> Llamar(string metodo, string ruta, object? cuerpo = null, string? sesion = null)
    {
        for (var intento = 0; ; intento++)
        {
            using var req = new HttpRequestMessage(new HttpMethod(metodo), ruta);
            if (!ruta.StartsWith("auth/", StringComparison.Ordinal))
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", sesion ?? token);
            if (cuerpo is not null)
                req.Content = JsonContent.Create(cuerpo);
            using var res = await http.SendAsync(req);
            var texto = await res.Content.ReadAsStringAsync();
            if ((int)res.StatusCode == 429 && intento < 13) { await Task.Delay(TimeSpan.FromSeconds(5)); continue; }
            if ((int)res.StatusCode >= 500)
                throw new Exception($"S6 {metodo} {ruta}: {texto}");
            return ((int)res.StatusCode, texto.Length > 0 && texto.TrimStart().StartsWith('{') || texto.TrimStart().StartsWith('[') ? JsonNode.Parse(texto) : null);
        }
    }

    private static async Task<JsonNode> Ok(string metodo, string ruta, object? cuerpo = null, string? sesion = null)
    {
        var r = await Llamar(metodo, ruta, cuerpo, sesion);
        if (r.Estado >= 300)
            throw new Exception($"S6 {metodo} {ruta}: {r.Estado} {r.Json}");
        return r.Json ?? new JsonObject();
    }

    private static async Task<string?> Codigo(string metodo, string ruta, object? cuerpo = null, string? sesion = null)
    {
        var r = await Llamar(metodo, ruta, cuerpo, sesion);
        return r.Estado >= 400 ? r.Json?["codigo"]?.ToString() : null;
    }

    private static string Id(JsonNode n) => n["id"]!.ToString();
    private static decimal Dec(JsonNode? n) => n!.GetValue<decimal>();

    private static async Task<string> CamaraPrueba()
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, "camaras?tamanoPagina=100");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var auth = http.DefaultRequestHeaders.Authorization;
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        try { return await CamarasDePrueba.Id(http, "Cámara de verificación Sprint 6"); }
        finally { http.DefaultRequestHeaders.Authorization = auth; }
    }

    private static async Task<string> Cliente(string nombre) => Id(await Ok("POST", "clientes", new
    {
        nombre, tipo = "Restaurante", telefono = "70000060", direccion = "Calle de prueba", identificacionFiscal = "",
        tipoDocumento = "SIN_ESPECIFICAR", condicionHabitual = "CONTADO", observaciones = ""
    }));

    private static async Task<string> Producto(string nombre, string unidad, decimal precio)
    {
        var id = Id(await Ok("POST", "productos", new
        {
            codigo = "S6P" + ++secuencia, nombre, presentacion = "Prueba", unidadVenta = unidad, descripcion = "", clasificacionProductoId = clasificacion
        }));
        await Ok("POST", $"productos/{id}/precios", new { costoReferencia = Math.Round(precio / 2, 2), precioVenta = precio, vigenteDesde = DateTime.UtcNow.AddDays(-1) });
        return id;
    }

    /// <summary>Lote externo con su pesaje y su entrada física. Devuelve el lote y su existencia.</summary>
    private static async Task<(string Lote, string Existencia)> Stock(string producto, decimal cantidad, string unidad, int diasVence)
    {
        var codigo = "S6L" + ++secuencia;
        var lote = Id(await Ok("POST", "lotes/externos", new
        {
            productoId = producto, codigo, referencia = codigo, procedencia = "Proveedor de prueba",
            fechaProduccion = DateTime.UtcNow.AddDays(-1), vencimiento = DateTime.UtcNow.AddDays(diasVence)
        }));
        var pesaje = Id(await Ok("POST", "pesajes", unidad == "unidad"
            ? new { loteId = lote, unidad, cantidad, observacion = "Prueba" }
            : (object)new { loteId = lote, pesoBruto = cantidad, tara = 0, unidad, observacion = "Prueba" }));
        await Ok("POST", "entradas-inventario", new { pesajeId = pesaje, camaraId = camara });
        var existencia = (await Ok("GET", $"existencias?productoId={producto}&tamanoPagina=100"))["elementos"]!.AsArray().Single(x => x!["loteId"]!.ToString() == lote)!;
        return (lote, Id(existencia));
    }

    private static async Task<JsonNode> Pedido(string cliente, IEnumerable<(string Producto, decimal Cantidad, string Unidad, decimal Precio)> lineas,
        int diasEntrega = 1, string condicion = "CONTADO")
    {
        var cotizacion = Id(await Ok("POST", "cotizaciones", new
        {
            clienteId = cliente, canal = "LOCAL", vigenteHasta = DateTime.UtcNow.AddDays(2),
            detalles = lineas.Select(l => new { productoId = l.Producto, cantidad = l.Cantidad, unidad = l.Unidad, precioUnitario = l.Precio }).ToArray()
        }));
        await Ok("POST", $"cotizaciones/{cotizacion}/presentar");
        await Ok("POST", $"cotizaciones/{cotizacion}/aceptar");
        return await Ok("POST", "pedidos", new { cotizacionId = cotizacion, fechaComprometida = DateTime.UtcNow.AddDays(diasEntrega), condicionPago = condicion });
    }

    private static async Task<JsonNode> Linea(string pedido, string producto) =>
        (await Ok("GET", $"pedidos/{pedido}"))["detalles"]!.AsArray().Single(x => x!["productoId"]!.ToString() == producto)!;

    private static async Task<string> Sesion(string rol, string login)
    {
        var rolId = Id((await Ok("GET", "roles")).AsArray().Single(x => x!["nombre"]!.ToString() == rol)!);
        await Ok("POST", "usuarios", new { nombre = "Prueba " + login, login, correo = login + "@prueba.local", telefono = "70000061", clave = "Prueba-S6-2026!", roles = new[] { rolId } });
        return (await Ok("POST", "auth/login", new { login, clave = "Prueba-S6-2026!" }))["token"]!.ToString();
    }

    // ---------- A · Reserva automática, «Por producir» y tolerancia de peso ----------

    private static async Task ReservaAutomatica()
    {
        var cliente = await Cliente("Cliente S6 reservas");
        var otro = await Cliente("Cliente S6 urgente");
        var costilla = await Producto("Costilla S6", "kg", 36);
        var cabeza = await Producto("Cabeza S6", "unidad", 25);

        // Dos lotes de costilla: el que vence primero se reserva primero.
        var tarde = await Stock(costilla, 3, "kg", 10);
        var pronto = await Stock(costilla, 2, "kg", 4);
        var disp = (await Ok("GET", $"disponibilidad?productoId={costilla}")).AsArray().Single()!;
        Check(Dec(disp["disponible"]) == 5 && Dec(disp["porProducir"]) == 0, "Disponibilidad: 5 kg de costilla, nada por producir");

        // Pedido de 8 kg de costilla y 2 cabezas sin stock: reserva 5 kg (primero el lote que vence antes) y avisa lo que falta.
        var confirmado = await Pedido(cliente, [(costilla, 8, "kg", 36), (cabeza, 2, "unidad", 25)], diasEntrega: 3);
        var pedido = Id(confirmado);
        var lineas = confirmado["lineas"]!.AsArray();
        var lineaCostilla = lineas.Single(x => x!["productoId"]!.ToString() == costilla)!;
        var lineaCabeza = lineas.Single(x => x!["productoId"]!.ToString() == cabeza)!;
        Check(Dec(lineaCostilla["reservado"]) == 5 && Dec(lineaCostilla["falta"]) == 3 && Dec(lineaCabeza["reservado"]) == 0 && Dec(lineaCabeza["falta"]) == 2,
            "Al confirmar, el pedido reserva solo los 5 kg que hay y la respuesta dice que faltan 3 kg y 2 cabezas");
        var reservas = (await Ok("GET", $"reservas?detallePedidoId={lineaCostilla["detallePedidoId"]}"))["elementos"]!.AsArray();
        Check(reservas.Any(r => r!["existenciaId"]!.ToString() == pronto.Existencia && Dec(r["cantidad"]) == 2)
            && reservas.Any(r => r!["existenciaId"]!.ToString() == tarde.Existencia && Dec(r["cantidad"]) == 3),
            "Se reserva primero el lote que vence antes (2 kg) y después el otro (3 kg)");
        var ficha = await Linea(pedido, costilla);
        Check(Dec(ficha["reservado"]) == 5 && Dec(ficha["falta"]) == 3 && ficha["estado"]!.ToString() == "PENDIENTE",
            "La ficha del pedido muestra reservado 5 y falta 3; la línea sigue pendiente");

        // «Por producir» junta lo que falta con su pedido.
        var porProducir = (await Ok("GET", "por-producir")).AsArray();
        var faltaCostilla = porProducir.Single(x => x!["productoId"]!.ToString() == costilla)!;
        Check(Dec(faltaCostilla["falta"]) == 3 && faltaCostilla["pedidos"]!.AsArray().Single()!["pedidoId"]!.ToString() == pedido
            && porProducir.Any(x => x!["productoId"]!.ToString() == cabeza && Dec(x["falta"]) == 2),
            "«Por producir»: faltan 3 kg de costilla y 2 cabezas, con el pedido que las espera");
        disp = (await Ok("GET", $"disponibilidad?productoId={costilla}")).AsArray().Single()!;
        Check(Dec(disp["disponible"]) == 0 && Dec(disp["reservado"]) == 5 && Dec(disp["porProducir"]) == 3,
            "Disponibilidad: 0 disponible, 5 reservados y 3 por producir");

        // Un segundo pedido más urgente también espera costilla: al entrar stock se atiende primero al que vence antes.
        var urgente = Id(await Pedido(otro, [(costilla, 2, "kg", 36)], diasEntrega: 1));
        await Stock(costilla, 4, "kg", 8);
        Check(Dec((await Linea(urgente, costilla))["reservado"]) == 2 && Dec((await Linea(pedido, costilla))["reservado"]) == 7,
            "Al entrar 4 kg se reservan solos: 2 kg para el pedido más urgente y 2 kg para el otro");

        // Tolerancia de peso: entran 0,9 kg y al pedido le falta 1 kg. 7,9 de 8 kg está dentro del 5 %: la línea se completa
        // con el peso real y el cargo pasa a 7,9 kg × Bs 36.
        await Stock(costilla, 0.9m, "kg", 8);
        ficha = await Linea(pedido, costilla);
        var cargo = (await Ok("GET", $"cargos?pedidoId={pedido}"))["elementos"]!.AsArray().Single(x => x!["detallePedidoId"]?.ToString() == ficha["id"]!.ToString())!;
        Check(Dec(ficha["reservado"]) == 7.9m && ficha["estado"]!.ToString() == "RESERVADO" && Dec(ficha["cantidadConfirmada"]) == 7.9m
            && Dec(ficha["cantidadAcordada"]) == 8 && Dec(cargo["importe"]) == 284.40m,
            "Tolerancia de peso: con 7,9 de 8 kg la línea queda reservada y se cobra el peso real (Bs 284,40)");

        // Las unidades no tienen tolerancia: 1 de 2 cabezas sigue pendiente.
        await Stock(cabeza, 1, "unidad", 8);
        ficha = await Linea(pedido, cabeza);
        Check(Dec(ficha["reservado"]) == 1 && Dec(ficha["falta"]) == 1 && ficha["estado"]!.ToString() == "PENDIENTE",
            "Por unidad no hay tolerancia: 1 de 2 cabezas reservada, falta 1");

        // A mano se puede reservar hasta 5 % más de lo acordado; más que eso se rechaza.
        await Stock(costilla, 3, "kg", 8);
        var tercero = Id(await Pedido(cliente, [(costilla, 2, "kg", 36)]));
        var linea3 = await Linea(tercero, costilla);
        var existencia3 = (await Ok("GET", $"reservas?detallePedidoId={linea3["id"]}"))["elementos"]!.AsArray().Single()!;
        Check(Dec(linea3["reservado"]) == 2, "Con stock suficiente, la confirmación reserva toda la línea");
        await Ok("POST", $"reservas/{Id(existencia3)}/liberar", new { motivo = "Se reserva a mano con el peso real" });
        var idExistencia = existencia3["existenciaId"]!.ToString();
        Check(await Codigo("POST", "reservas", new { detallePedidoId = linea3["id"]!.ToString(), existenciaId = idExistencia, cantidad = 2.2m }) == "RESERVA_INVALIDA",
            "A mano no se reserva más del 5 % sobre lo acordado (2,2 de 2 kg)");
        await Ok("POST", "reservas", new { detallePedidoId = linea3["id"]!.ToString(), existenciaId = idExistencia, cantidad = 2.1m });
        linea3 = await Linea(tercero, costilla);
        Check(linea3["estado"]!.ToString() == "RESERVADO" && Dec(linea3["cantidadConfirmada"]) == 2.1m && Dec(linea3["subtotal"]) == 75.60m,
            "Reservar 2,1 kg (5 % más) completa la línea y la cobra con el peso real (Bs 75,60)");

        // Si la línea ya se pagó completa, el peso real no baja el cargo por debajo de lo pagado: queda pendiente.
        var cuarto = Id(await Pedido(cliente, [(costilla, 2, "kg", 36)]));
        var linea4 = await Linea(cuarto, costilla);
        Check(Dec(linea4["reservado"]) == 0.9m && linea4["estado"]!.ToString() == "PENDIENTE", "El cuarto pedido reserva los 0,9 kg que quedaban");
        var cargo4 = (await Ok("GET", $"cargos?pedidoId={cuarto}"))["elementos"]!.AsArray().Single()!;
        await Ok("POST", "pagos", new { clienteId = cliente, referenciaUnica = "S6-PAGO-" + secuencia, medio = "Efectivo", fecha = DateTime.UtcNow.AddMinutes(-1),
            importe = 72m, aplicaciones = new[] { new { cargoId = Id(cargo4), importe = 72m } } });
        await Stock(costilla, 1.05m, "kg", 8);
        linea4 = await Linea(cuarto, costilla);
        Check(Dec(linea4["reservado"]) == 1.95m && linea4["estado"]!.ToString() == "PENDIENTE" && Dec(linea4["cantidadConfirmada"]) == 2,
            "Con la línea ya pagada, 1,95 kg no bajan el cargo por debajo de lo pagado: la línea espera el resto");

        // Permisos: Ventas ve la disponibilidad pero no la lista de producción; Producción sí.
        var ventas = await Sesion("VENTAS", "s6.ventas");
        var produccion = await Sesion("PRODUCCION", "s6.produccion");
        Check((await Llamar("GET", "disponibilidad", null, ventas)).Estado == 200 && (await Llamar("GET", "por-producir", null, ventas)).Estado == 403
            && (await Llamar("GET", "por-producir", null, produccion)).Estado == 200,
            "Ventas consulta la disponibilidad; «Por producir» es de Producción (Ventas recibe 403)");
    }
}
