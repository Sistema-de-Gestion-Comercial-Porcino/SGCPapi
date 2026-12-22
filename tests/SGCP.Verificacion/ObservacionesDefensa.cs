using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using SGCP.Api.Dominio.Enumeraciones;

/// <summary>
/// Sprint 6 · Observaciones de la defensa. Cada sección prueba con datos propios una de las mejoras: reserva automática,
/// «Por producir» y tolerancia de peso; venta directa; ajuste del pedido; garantía del crédito; descuento por fidelidad;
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

    private static bool servidor;

    public static async Task Ejecutar(HttpClient cliente, bool conServidor = false)
    {
        http = cliente;
        servidor = conServidor;
        token = (await Ok("POST", "auth/login", new { login = "admin", clave = "Prueba-local-2026!" }))["token"]!.ToString();
        clasificacion = Id(await Ok("POST", "clasificaciones", new { codigo = "S6CLS", nombre = "Clasificación Sprint 6", familia = "CARNE_FRESCA", descripcion = "Prueba aislada" }));
        camara = await CamaraPrueba();
        await ReservaAutomatica();
        await AjustePedido();
        await GarantiaCredito();
        await Fidelidad();
        await VentaRapida();
        await NumeracionAutomatica();
        await MostradorYClientes();
        await Seguimiento();
        await TrazabilidadYQr();
        await StockMinimo();
        await FotosYCatalogo();
        await PromocionesYAtencion();
        Console.WriteLine($"RESULTADO SPRINT 6: {total} comprobaciones correctas.");
    }

    // ---------- Ayudantes ----------

    private static async Task<(int Estado, JsonNode? Json)> Llamar(string metodo, string ruta, object? cuerpo = null, string? sesion = null)
    {
        for (var intento = 0; ; intento++)
        {
            using var req = new HttpRequestMessage(new HttpMethod(metodo), ruta);
            if (!ruta.StartsWith("auth/", StringComparison.Ordinal) && !ruta.StartsWith("seguimiento/", StringComparison.Ordinal)
                && !ruta.StartsWith("catalogo-publico/", StringComparison.Ordinal))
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
        await Ok("POST", "pagos", new { clienteId = cliente, comprobante = "S6-PAGO-" + secuencia, medio = "Efectivo", fecha = DateTime.UtcNow.AddMinutes(-1),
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

    // ---------- B · Ajuste del pedido confirmado y «entregar solo lo reservado» ----------

    private static async Task AjustePedido()
    {
        var cliente = await Cliente("Cliente S6 ajuste");
        var lomo = await Producto("Lomo S6", "kg", 40);
        var pierna = await Producto("Pierna S6", "kg", 30);
        await Stock(lomo, 3, "kg", 8);
        var pedido = Id(await Pedido(cliente, [(lomo, 5, "kg", 40), (pierna, 2, "kg", 30)]));
        var repartidor = Id(await Ok("POST", "usuarios", new { nombre = "Repartidor S6", login = "s6.entrega", correo = "s6.entrega@prueba.local", telefono = "70000062",
            clave = "Prueba-S6-2026!", roles = new[] { Id((await Ok("GET", "roles")).AsArray().Single(x => x!["nombre"]!.ToString() == "ENTREGA")!) } }));
        object Entrega() => new { pedidoId = pedido, responsableId = repartidor, rutaId = (string?)null, modalidad = "RETIRO_LOCAL", fechaPrevista = DateTime.UtcNow.AddDays(1) };
        Check(await Codigo("POST", "entregas", Entrega()) == "PEDIDO_INCOMPLETO", "Sin la pierna reservada, el pedido no se puede preparar");

        var lineaLomo = Id(await Linea(pedido, lomo));
        var lineaPierna = Id(await Linea(pedido, pierna));
        Check(await Codigo("POST", $"pedidos/{pedido}/ajustar", new { motivo = "Más lomo", lineas = new[] { new { detallePedidoId = lineaLomo, cantidad = 6m } } }) == "AJUSTE_INVALIDO",
            "El ajuste solo reduce: subir el lomo a 6 kg se rechaza");
        Check(await Codigo("POST", $"pedidos/{pedido}/ajustar", new { motivo = "Igual", lineas = new[] { new { detallePedidoId = lineaLomo, cantidad = 5m } } }) == "AJUSTE_SIN_CAMBIOS",
            "Un ajuste sin cambios se rechaza");
        Check(await Codigo("POST", $"pedidos/{pedido}/ajustar", new { motivo = "Todo", lineas = new[] { new { detallePedidoId = lineaLomo, cantidad = 0m }, new { detallePedidoId = lineaPierna, cantidad = 0m } } }) == "AJUSTE_VACIO",
            "Quitar todas las líneas se rechaza: para eso se cancela el pedido");
        Check(await Codigo("POST", $"pedidos/{pedido}/ajustar", new { motivo = "", lineas = new[] { new { detallePedidoId = lineaPierna, cantidad = 0m } } }) is not null,
            "El ajuste exige el motivo");

        var ajuste = await Ok("POST", $"pedidos/{pedido}/entregar-lo-reservado", new { motivo = "El cliente se lleva lo que hay" });
        var ficha = await Ok("GET", $"pedidos/{pedido}");
        var fLomo = ficha["detalles"]!.AsArray().Single(x => Id(x!) == lineaLomo)!;
        var fPierna = ficha["detalles"]!.AsArray().Single(x => Id(x!) == lineaPierna)!;
        var cargos = (await Ok("GET", $"cargos?pedidoId={pedido}"))["elementos"]!.AsArray();
        Check(Dec(ajuste["totalProductos"]) == 120 && fLomo["estado"]!.ToString() == "RESERVADO" && Dec(fLomo["cantidadConfirmada"]) == 3
            && fPierna["estado"]!.ToString() == "CANCELADO" && Dec(fPierna["cantidadConfirmada"]) == 0 && Dec(ficha["total"]) == 120,
            "«Entregar solo lo reservado»: el lomo baja a 3 kg y la pierna sale del pedido; total Bs 120");
        Check(cargos.Single(x => x!["detallePedidoId"]!.ToString() == lineaPierna)!["anulado"]!.GetValue<bool>()
            && Dec(cargos.Single(x => x!["detallePedidoId"]!.ToString() == lineaLomo)!["importe"]) == 120,
            "El cargo de la pierna queda anulado y el del lomo pasa a Bs 120");
        Check(!(await Ok("GET", "por-producir")).AsArray().Any(x => x!["pedidos"]!.AsArray().Any(p => p!["pedidoId"]!.ToString() == pedido)),
            "El pedido ajustado ya no figura en «Por producir»");
        Check(await Codigo("POST", $"pedidos/{pedido}/entregar-lo-reservado", new { motivo = "Otra vez" }) == "AJUSTE_SIN_CAMBIOS",
            "Con todo reservado, «entregar lo reservado» no tiene nada que cambiar");
        await Ok("POST", "entregas", Entrega());
        var preparada = (await Ok("GET", $"pedidos/{pedido}"))["detalles"]!.AsArray();
        Check(preparada.Single(x => Id(x!) == lineaLomo)!["estado"]!.ToString() == "PREPARADO" && preparada.Single(x => Id(x!) == lineaPierna)!["estado"]!.ToString() == "CANCELADO",
            "Ahora se prepara: el lomo queda preparado y la pierna quitada sigue cancelada");
        Check(await Codigo("POST", $"pedidos/{pedido}/ajustar", new { motivo = "Tarde", lineas = new[] { new { detallePedidoId = lineaLomo, cantidad = 1m } } }) == "ENTREGA_EN_CURSO",
            "Con la entrega preparada ya no se ajusta el pedido");

        // Ajuste parcial con stock: el lomo baja de 4 a 2,5 kg y se liberan 1,5 kg; un pedido que esperaba los toma con «Reservar lo disponible».
        await Stock(lomo, 4, "kg", 8);
        var grande = Id(await Pedido(cliente, [(lomo, 4, "kg", 40)]));
        var espera = Id(await Pedido(cliente, [(lomo, 1.5m, "kg", 40)], diasEntrega: 2));
        Check(Dec((await Linea(grande, lomo))["reservado"]) == 4 && Dec((await Linea(espera, lomo))["reservado"]) == 0, "El pedido grande reserva los 4 kg; el otro espera");
        await Ok("POST", $"pedidos/{grande}/ajustar", new { motivo = "El cliente pide menos", lineas = new[] { new { detallePedidoId = Id(await Linea(grande, lomo)), cantidad = 2.5m } } });
        var lineaGrande = await Linea(grande, lomo);
        Check(Dec(lineaGrande["reservado"]) == 2.5m && Dec(lineaGrande["cantidadAcordada"]) == 2.5m && Dec(lineaGrande["subtotal"]) == 100,
            "El ajuste deja 2,5 kg reservados y la línea en Bs 100");
        var repartido = (await Ok("POST", "por-producir/reservar")).AsArray();
        Check(repartido.Any(x => x!["pedidoId"]!.ToString() == espera && Dec(x["reservadoAhora"]) == 1.5m) && Dec((await Linea(espera, lomo))["reservado"]) == 1.5m,
            "«Reservar lo disponible» le da los 1,5 kg liberados al pedido que esperaba");

        // No baja un cargo por debajo de lo pagado.
        var pagado = Id(await Pedido(cliente, [(lomo, 2, "kg", 40)]));
        var cargo = (await Ok("GET", $"cargos?pedidoId={pagado}"))["elementos"]!.AsArray().Single()!;
        await Ok("POST", "pagos", new { clienteId = cliente, comprobante = "S6-AJ-" + secuencia, medio = "QR", fecha = DateTime.UtcNow.AddMinutes(-1),
            importe = 80m, aplicaciones = new[] { new { cargoId = Id(cargo), importe = 80m } } });
        Check(await Codigo("POST", $"pedidos/{pagado}/ajustar", new { motivo = "Menos", lineas = new[] { new { detallePedidoId = Id(await Linea(pagado, lomo)), cantidad = 1m } } }) == "PAGO_MAYOR_AL_AJUSTE",
            "Una línea pagada (Bs 80) no baja a 1 kg (Bs 40): primero se anula el pago");
    }

    // ---------- C · Garantía para vender a crédito ----------
    private static async Task GarantiaCredito()
    {
        var cliente = await Cliente("Cliente S6 crédito");
        var chuleta = await Producto("Chuleta S6", "kg", 100);
        await Stock(chuleta, 10, "kg", 9);
        var pedido = Id(await Pedido(cliente, [(chuleta, 2, "kg", 100)], condicion: "CREDITO_ACORDADO"));
        object Credito(decimal importe, DateTime vence) => new { modalidad = "CREDITO_ACORDADO", importeAutorizado = importe, vencimiento = vence };
        Check(await Codigo("POST", $"pedidos/{pedido}/condiciones-pago", Credito(200, DateTime.UtcNow.AddDays(7))) == "GARANTIA_REQUERIDA",
            "Sin garantía no se autoriza el crédito");
        Check(await Codigo("POST", $"pedidos/{pedido}/garantias", new { tipo = "CHEQUE", importe = 0m, descripcion = "Cheque" }) == "IMPORTE_INVALIDO",
            "La garantía necesita un importe positivo");
        Check(await Codigo("POST", $"pedidos/{pedido}/garantias", new { tipo = "CHEQUE", importe = 50m, descripcion = " " }) is not null,
            "La garantía necesita una descripción");
        await Ok("POST", $"pedidos/{pedido}/garantias", new { tipo = "CHEQUE", importe = 50m, descripcion = "Cheque Banco Unión", referencia = "CH-001" });
        var (estado, json) = await Llamar("POST", $"pedidos/{pedido}/condiciones-pago", Credito(200, DateTime.UtcNow.AddDays(7)));
        Check(estado == 409 && json!["codigo"]!.ToString() == "GARANTIA_REQUERIDA" && json.ToJsonString().Contains("60,00"),
            "Bs 50 no alcanzan: el mínimo es el 30 % del crédito (Bs 60)");
        await Ok("POST", $"pedidos/{pedido}/garantias", new { tipo = "PAGARE", importe = 10m, descripcion = "Pagaré firmado" });
        await Ok("POST", $"pedidos/{pedido}/condiciones-pago", Credito(200, DateTime.UtcNow.AddDays(7)));
        var garantias = (await Ok("GET", $"garantias?pedidoId={pedido}")).AsArray();
        Check(garantias.Count == 2 && garantias.All(g => g!["estado"]!.ToString() == "VIGENTE") && garantias.Sum(g => Dec(g!["importe"])) == 60
            && garantias.Any(g => g!["tipo"]!.ToString() == "CHEQUE" && g["referencia"]!.ToString() == "CH-001"),
            "Con Bs 60 en garantías (cheque + pagaré) el crédito se autoriza y queda registrado");
        var cheque = Id(garantias.Single(g => g!["tipo"]!.ToString() == "CHEQUE")!);
        Check(await Codigo("POST", $"garantias/{cheque}/devolver", new { motivo = "Pidió el cheque" }) == "GARANTIA_CON_SALDO",
            "La garantía no se devuelve mientras el pedido debe");
        Check(await Codigo("POST", $"garantias/{cheque}/ejecutar", new { motivo = "Cobrar" }) == "GARANTIA_NO_EJECUTABLE",
            "Un crédito que todavía no vence no permite ejecutar la garantía");
        var cargo = (await Ok("GET", $"cargos?pedidoId={pedido}"))["elementos"]!.AsArray().Single()!;
        await Ok("POST", "pagos", new { clienteId = cliente, comprobante = "S6-GAR-" + ++secuencia, medio = "QR", fecha = DateTime.UtcNow.AddMinutes(-1),
            importe = 200m, aplicaciones = new[] { new { cargoId = Id(cargo), importe = 200m } } });
        await Ok("POST", $"garantias/{cheque}/devolver", new { motivo = "Pagó todo el crédito" });
        Check((await Ok("GET", $"garantias?pedidoId={pedido}&estado=DEVUELTA")).AsArray().Single()!["id"]!.ToString() == cheque,
            "Pagado el pedido, el cheque se devuelve al cliente");
        Check(await Codigo("POST", $"garantias/{cheque}/devolver", new { motivo = "Otra vez" }) == "GARANTIA_CERRADA",
            "Una garantía devuelta no se vuelve a devolver");

        // Crédito vencido: la garantía cubre la deuda.
        var vencido = Id(await Pedido(cliente, [(chuleta, 3, "kg", 100)], condicion: "CREDITO_ACORDADO"));
        var deposito = Id(await Ok("POST", $"pedidos/{vencido}/garantias", new { tipo = "DEPOSITO", importe = 120m, descripcion = "Depósito en efectivo" }));
        await Ok("POST", $"pedidos/{vencido}/condiciones-pago", Credito(300, DateTime.UtcNow.AddSeconds(3)));
        await Task.Delay(3500);
        var ejecutada = await Ok("POST", $"garantias/{deposito}/ejecutar", new { motivo = "Venció el crédito sin pago" });
        var saldo = Dec((await Ok("GET", $"saldos?pedidoId={vencido}"))["total"]);
        var registro = (await Ok("GET", $"garantias?pedidoId={vencido}")).AsArray().Single()!;
        Check(Dec(ejecutada["cobrado"]) == 120 && saldo == 180 && registro["estado"]!.ToString() == "EJECUTADA" && registro["pagoId"] is not null,
            "Vencido el crédito, se ejecuta el depósito: Bs 120 pasan a pago y el pedido debe Bs 180");
        Check(await Codigo("POST", $"garantias/{deposito}/ejecutar", new { motivo = "Otra vez" }) == "GARANTIA_CERRADA",
            "Una garantía ejecutada no se ejecuta dos veces");

        // Con un crédito vencido sin pagar, no hay otro crédito; el recordatorio de WhatsApp queda listo.
        var otro = Id(await Pedido(cliente, [(chuleta, 1, "kg", 100)], condicion: "CREDITO_ACORDADO"));
        await Ok("POST", $"pedidos/{otro}/garantias", new { tipo = "CHEQUE", importe = 100m, descripcion = "Cheque" });
        var (estadoDeuda, deuda) = await Llamar("POST", $"pedidos/{otro}/condiciones-pago", Credito(100, DateTime.UtcNow.AddDays(7)));
        Check(estadoDeuda == 409 && deuda!["codigo"]!.ToString() == "CLIENTE_CON_DEUDA_VENCIDA" && deuda.ToJsonString().Contains("180,00"),
            "Con Bs 180 de crédito vencido, el cliente no recibe otro crédito");
        var recordatorio = (await Ok("GET", "recordatorios-cobro")).AsArray().Single(x => x!["pedidoId"]!.ToString() == vencido)!;
        Check(recordatorio["estado"]!.ToString() == "VENCIDO" && Dec(recordatorio["saldo"]) == 180
            && recordatorio["enlaceWhatsApp"]!.ToString().StartsWith("https://wa.me/59170000060?text=") && recordatorio["mensaje"]!.ToString().Contains("venció"),
            "El recordatorio del crédito vencido trae el mensaje y el enlace de WhatsApp (+591)");
        Check(!(await Ok("GET", "recordatorios-cobro")).AsArray().Any(x => x!["pedidoId"]!.ToString() == pedido), "Un crédito pagado no sale en los recordatorios");

        // Contado no pide garantía.
        var contado = Id(await Pedido(cliente, [(chuleta, 1, "kg", 100)]));
        Check((await Llamar("POST", $"pedidos/{contado}/condiciones-pago", new { modalidad = "CONTADO", importeAutorizado = 0 })).Estado == 201,
            "La venta al contado no pide garantía");
    }

    // ---------- D · Descuento por fidelidad ----------
    private static async Task Fidelidad()
    {
        var regla = await Ok("GET", "fidelidad");
        Check(regla["activa"]!.GetValue<bool>() && regla["mesesAntiguedad"]!.GetValue<int>() == 6 && regla["pedidosMinimos"]!.GetValue<int>() == 5 && Dec(regla["porcentaje"]) == 5,
            "Regla inicial: 5 % para clientes con 6 meses y 5 pedidos");
        var ventas = await Sesion("VENTAS", "s6.ventas.fiel");
        Check((await Llamar("PUT", "fidelidad", new { activa = true, mesesAntiguedad = 0, pedidosMinimos = 2, porcentaje = 10m }, ventas)).Estado == 403,
            "Ventas consulta la regla pero no la cambia");
        Check(await Codigo("PUT", "fidelidad", new { activa = true, mesesAntiguedad = 0, pedidosMinimos = 2, porcentaje = 40m }) == "FIDELIDAD_INVALIDA",
            "El descuento no pasa del 30 %");
        await Ok("PUT", "fidelidad", new { activa = true, mesesAntiguedad = 0, pedidosMinimos = 2, porcentaje = 10m });
        try
        {
            var cliente = await Cliente("Cliente S6 fiel");
            var paleta = await Producto("Paleta S6", "kg", 50);
            await Stock(paleta, 20, "kg", 9);
            var primero = await Pedido(cliente, [(paleta, 2, "kg", 50)]);
            Check(Dec(primero["descuentoFidelidad"]) == 0, "Primer pedido sin descuento");
            var fiel = (await Ok("GET", $"clientes-fieles?clienteId={cliente}")).AsArray().Single()!;
            Check(!fiel["elegible"]!.GetValue<bool>() && fiel["pedidos"]!.GetValue<int>() == 1 && fiel["motivo"]!.ToString().Contains("1 pedidos"),
                "Con un pedido le falta uno para ser cliente fiel");
            await Pedido(cliente, [(paleta, 2, "kg", 50)]);
            fiel = (await Ok("GET", "clientes-fieles?soloElegibles=true", null, ventas)).AsArray().Single(x => x!["clienteId"]!.ToString() == cliente)!;
            Check(fiel["elegible"]!.GetValue<bool>() && Dec(fiel["totalComprado"]) == 200, "Con dos pedidos ya es cliente fiel (Ventas lo ve en el reporte)");
            var tercero = await Pedido(cliente, [(paleta, 4, "kg", 50)]);
            var pedido = Id(tercero);
            var cargos = (await Ok("GET", $"cargos?pedidoId={pedido}"))["elementos"]!.AsArray();
            var descuento = cargos.Single(x => x!["tipo"]!.ToString() == "AJUSTE")!;
            Check(Dec(tercero["descuentoFidelidad"]) == 10 && Dec(descuento["importe"]) == -20 && descuento["concepto"]!.ToString().StartsWith("Descuento por fidelización (10 %)")
                && Dec((await Ok("GET", $"saldos?pedidoId={pedido}"))["total"]) == 180,
                "El tercer pedido (Bs 200) lleva 10 % de descuento: debe Bs 180");
            Check(Dec((await Ok("GET", $"pedidos/{pedido}"))["descuentoFidelidad"]) == 10, "La ficha del pedido muestra el descuento");
            await Ok("POST", $"pedidos/{pedido}/ajustar", new { motivo = "Lleva la mitad", lineas = new[] { new { detallePedidoId = Id(await Linea(pedido, paleta)), cantidad = 2m } } });
            cargos = (await Ok("GET", $"cargos?pedidoId={pedido}"))["elementos"]!.AsArray();
            Check(Dec(cargos.Single(x => x!["tipo"]!.ToString() == "AJUSTE")!["importe"]) == -10 && Dec((await Ok("GET", $"saldos?pedidoId={pedido}"))["total"]) == 90,
                "Al bajar el pedido a Bs 100 el descuento se recalcula (Bs 10) y debe Bs 90");
            var producto = cargos.Single(x => x!["tipo"]!.ToString() == "PRODUCTO")!;
            await Ok("POST", "pagos", new { clienteId = cliente, comprobante = "S6-FIEL-" + ++secuencia, medio = "EFECTIVO", fecha = DateTime.UtcNow.AddMinutes(-1),
                importe = 90m, aplicaciones = new[] { new { cargoId = Id(producto), importe = 90m } } });
            Check(Dec((await Ok("GET", $"saldos?pedidoId={pedido}"))["total"]) == 0, "Con Bs 90 pagados el pedido queda saldado");
            await Ok("PUT", "fidelidad", new { activa = false, mesesAntiguedad = 0, pedidosMinimos = 2, porcentaje = 10m });
            Check(Dec((await Pedido(cliente, [(paleta, 1, "kg", 50)]))["descuentoFidelidad"]) == 0
                && (await Ok("GET", $"clientes-fieles?clienteId={cliente}")).AsArray().Single()!["motivo"]!.ToString().Contains("desactivado"),
                "Con la regla desactivada no se descuenta");
        }
        finally
        {
            await Ok("PUT", "fidelidad", new { activa = true, mesesAntiguedad = 6, pedidosMinimos = 5, porcentaje = 5m });
        }
    }

    // ---------- E · Venta directa ----------
    private static async Task VentaRapida()
    {
        var cliente = await Cliente("Cliente S6 venta directa");
        var costilla = await Producto("Costilla VR S6", "kg", 60);
        var chorizo = await Producto("Chorizo VR S6", "unidad", 5);
        await Stock(costilla, 5, "kg", 9);
        await Stock(chorizo, 20, "unidad", 9);
        object Venta(object[] lineas, string modalidad = "CONTADO", object? pago = null, object? garantia = null, DateTime? vence = null) =>
            new { clienteId = cliente, lineas, modalidad, pago, garantia, vencimiento = vence };
        async Task<decimal> Deuda() => Dec((await Ok("GET", $"saldos?clienteId={cliente}"))["total"]);

        var simple = await Ok("POST", "ventas-rapidas", Venta([new { productoId = costilla, cantidad = 3m }, new { productoId = chorizo, cantidad = 10m }]));
        var pedido = simple["pedidoId"]!.ToString();
        var condiciones = (await Ok("GET", $"pedidos/{pedido}/condiciones-pago")).AsArray();
        Check(Dec(simple["total"]) == 230 && simple["completo"]!.GetValue<bool>() && simple["modalidad"]!.ToString() == "CONTADO"
            && (await Ok("GET", $"pedidos/{pedido}"))["estadoComercial"]!.ToString() == "CONFIRMADO" && condiciones.Single()!["modalidad"]!.ToString() == "CONTADO",
            "Venta directa al contado: un paso deja el pedido confirmado, reservado (Bs 230) y con su condición");
        var parcial = await Ok("POST", "ventas-rapidas", Venta([new { productoId = costilla, cantidad = 4m }], pago: new { importe = 100m, medio = "QR" }));
        var linea = parcial["lineas"]!.AsArray().Single()!;
        Check(!parcial["completo"]!.GetValue<bool>() && Dec(linea["reservado"]) == 2 && Dec(linea["falta"]) == 2 && Dec(parcial["pagado"]) == 100 && Dec(parcial["saldo"]) == 140,
            "Con 2 kg en cámara reserva 2, deja 2 por producir y registra el pago inicial de Bs 100");
        var deuda = await Deuda();
        Check(await Codigo("POST", "ventas-rapidas", Venta([new { productoId = costilla, cantidad = 2m }], "CREDITO_ACORDADO",
                new { importe = 20m, medio = "EFECTIVO" }, new { tipo = "PAGARE", importe = 20m, descripcion = "Pagaré" }, DateTime.UtcNow.AddDays(7))) == "GARANTIA_REQUERIDA"
            && await Deuda() == deuda,
            "Crédito de Bs 100 con garantía de Bs 20 se rechaza y no queda nada registrado");
        var credito = await Ok("POST", "ventas-rapidas", Venta([new { productoId = costilla, cantidad = 2m }], "CREDITO_ACORDADO",
            new { importe = 20m, medio = "EFECTIVO" }, new { tipo = "PAGARE", importe = 30m, descripcion = "Pagaré" }, DateTime.UtcNow.AddDays(7)));
        var condicion = (await Ok("GET", $"pedidos/{credito["pedidoId"]}/condiciones-pago")).AsArray().Single()!;
        Check(credito["modalidad"]!.ToString() == "CREDITO_ACORDADO" && Dec(credito["saldo"]) == 100 && Dec(condicion["importeAutorizado"]) == 100
            && (await Ok("GET", $"garantias?pedidoId={credito["pedidoId"]}")).AsArray().Count == 1,
            "A crédito: paga Bs 20, deja un pagaré de Bs 30 y el crédito queda por los Bs 100 restantes");
        var pagaTodo = await Ok("POST", "ventas-rapidas", Venta([new { productoId = chorizo, cantidad = 4m }], "CREDITO_ACORDADO", new { importe = 20m, medio = "QR" }, null, DateTime.UtcNow.AddDays(7)));
        Check(pagaTodo["modalidad"]!.ToString() == "CONTADO" && Dec(pagaTodo["saldo"]) == 0, "Si paga todo al momento, queda al contado aunque pidiera crédito");
        deuda = await Deuda();
        Check(await Codigo("POST", "ventas-rapidas", Venta([new { productoId = chorizo, cantidad = 1m }], pago: new { importe = 10m, medio = "QR" })) == "PAGO_MAYOR_AL_SALDO"
            && await Deuda() == deuda, "Un pago mayor que la venta se rechaza sin dejar el pedido creado");
        Check(await Codigo("POST", "ventas-rapidas", Venta([new { productoId = chorizo, cantidad = 1m }, new { productoId = chorizo, cantidad = 2m }])) == "VENTA_INVALIDA"
            && await Codigo("POST", "ventas-rapidas", Venta([new { productoId = chorizo, cantidad = 1m }], garantia: new { tipo = "CHEQUE", importe = 5m, descripcion = "Cheque" })) == "VENTA_INVALIDA",
            "Producto repetido o garantía en una venta al contado se rechazan");
        var sinPrecio = Id(await Ok("POST", "productos", new { codigo = "S6P" + ++secuencia, nombre = "Sin precio S6", presentacion = "Prueba", unidadVenta = "kg", descripcion = "", clasificacionProductoId = clasificacion }));
        Check(await Codigo("POST", "ventas-rapidas", Venta([new { productoId = sinPrecio, cantidad = 1m }])) == "SIN_PRECIO_VIGENTE", "Un producto sin precio vigente no se vende");
        var almacen = await Sesion("ALMACEN", "s6.almacen.vr");
        var ventas = await Sesion("VENTAS", "s6.ventas.vr");
        Check((await Llamar("POST", "ventas-rapidas", Venta([new { productoId = chorizo, cantidad = 1m }]), almacen)).Estado == 403
            && (await Llamar("POST", "ventas-rapidas", Venta([new { productoId = chorizo, cantidad = 1m }], pago: new { importe = 5m, medio = "QR" }), ventas)).Estado == 201,
            "Almacén no vende; Ventas sí, con su cobro");
    }

    // ---------- F · Números que pone el sistema y cobro en un paso ----------

    private static int Numero(string codigo) => int.Parse(codigo.Split('-').Last());

    private static async Task NumeracionAutomatica()
    {
        var cliente = await Cliente("Cliente S6 numeración");
        var lomo = await Producto("Lomo numeración S6", "kg", 50);
        await Stock(lomo, 30, "kg", 9);
        var p1 = Id(await Pedido(cliente, [(lomo, 2m, "kg", 50m)]));
        var p2 = Id(await Pedido(cliente, [(lomo, 3m, "kg", 50m)]));
        async Task<decimal> Saldo(string pedido) => Dec((await Ok("GET", $"saldos?pedidoId={pedido}"))["total"]);

        var primero = await Ok("POST", "pagos", new { clienteId = cliente, importe = 30m, fecha = DateTime.UtcNow.AddMinutes(-1), medio = "Efectivo", pedidoId = p2 });
        var segundo = await Ok("POST", "pagos", new { clienteId = cliente, importe = 10m, fecha = DateTime.UtcNow.AddMinutes(-1), medio = "Efectivo" });
        var r1 = primero["referencia"]!.ToString();
        var r2 = segundo["referencia"]!.ToString();
        Check(r1.StartsWith("REC-") && r2.StartsWith("REC-") && Numero(r2) == Numero(r1) + 1,
            $"El número del pago lo pone el sistema y es correlativo ({r1}, {r2})");
        Check(await Saldo(p2) == 120 && await Saldo(p1) == 90,
            "Sin repartir a mano: Bs 30 van al pedido indicado y Bs 10 al cargo más antiguo del cliente");
        Check(await Codigo("POST", "pagos", new { clienteId = cliente, importe = 500m, fecha = DateTime.UtcNow.AddMinutes(-1), medio = "Efectivo" }) == "PAGO_MAYOR_AL_SALDO",
            "Un pago mayor que lo que debe el cliente se rechaza");

        var clave = Guid.NewGuid();
        object Doble() => new { clienteId = cliente, importe = 5m, fecha = DateTime.UtcNow.AddMinutes(-1), medio = "QR", comprobante = "QR-778899", claveOperacion = clave };
        var envio1 = await Llamar("POST", "pagos", Doble());
        var envio2 = await Llamar("POST", "pagos", Doble());
        var pagos = (await Ok("GET", $"pagos?clienteId={cliente}&tamanoPagina=100"))["elementos"]!.AsArray();
        Check(envio1.Estado == 201 && envio2.Estado == 200 && Id(envio1.Json!) == Id(envio2.Json!) && pagos.Count == 3,
            "Si el mismo formulario llega dos veces (doble clic), se registra un solo pago");
        Check(await Codigo("POST", "pagos", new { clienteId = cliente, importe = 5m, fecha = DateTime.UtcNow.AddMinutes(-1), medio = "QR", comprobante = "QR-778899" }) == "COMPROBANTE_REPETIDO",
            "El mismo comprobante de QR no se registra dos veces");
        var recibo = await Ok("GET", $"pagos/{Id(envio1.Json!)}/recibo");
        Check(recibo["referencia"]!.ToString().StartsWith("REC-") && recibo["comprobante"]!.ToString() == "QR-778899",
            "El recibo lleva el número del sistema y el comprobante del QR");

        var sena = await Ok("POST", "senas", new { pedidoId = p1, importe = 20m, fecha = DateTime.UtcNow.AddMinutes(-1), medio = "Efectivo" });
        Check(sena["referencia"]!.ToString().StartsWith("REC-") && Numero(sena["referencia"]!.ToString()) > Numero(r2),
            "La seña también recibe su número de recibo sin escribirlo");

        async Task<string> LoteSinCodigo() => Id(await Ok("POST", "lotes/externos", new
        {
            productoId = lomo, referencia = "Guía del proveedor", procedencia = "Proveedor de prueba",
            fechaProduccion = DateTime.UtcNow.AddDays(-1), vencimiento = DateTime.UtcNow.AddDays(9)
        }));
        var la = await LoteSinCodigo();
        var lb = await LoteSinCodigo();
        string CodigoLote(JsonNode lista, string id) => lista["elementos"]!.AsArray().Single(x => Id(x!) == id)!["codigo"]!.ToString();
        var ca = CodigoLote(await Ok("GET", $"lotes?id={la}"), la);
        var cb = CodigoLote(await Ok("GET", $"lotes?ids={la},{lb}"), lb);
        Check(ca.StartsWith("LOT-") && Numero(cb) == Numero(ca) + 1, $"El lote del proveedor se numera solo ({ca}, {cb}); su guía va aparte");

        var animal = Id(await Ok("POST", "animales", new { identificacion = "S6-NUM-1", procedencia = "Granja", proveedor = "Proveedor", pesoIngreso = 100m }));
        await Ok("POST", $"animales/{animal}/controles-sanitarios", new { resultado = "APROBADO", observacion = "Sin observaciones", fecha = DateTime.UtcNow.AddMinutes(-30) });
        var orden = Id(await Ok("POST", "ordenes-produccion", new { tipo = "FAENEO", animalId = animal, inicioPrevisto = DateTime.UtcNow, finPrevisto = DateTime.UtcNow.AddHours(4), observacion = "Numeración S6" }));
        await Ok("POST", $"ordenes-produccion/{orden}/iniciar");
        var costilla = await Producto("Costilla numeración S6", "kg", 40);
        await Ok("POST", $"ordenes-produccion/{orden}/confirmar", new
        {
            resultados = new[] { new { productoId = lomo, vencimiento = DateTime.UtcNow.AddDays(9) }, new { productoId = costilla, vencimiento = DateTime.UtcNow.AddDays(9) } }
        });
        var producidos = (await Ok("GET", $"ordenes-produccion/{orden}"))["resultados"]!.AsArray().Select(x => x!["lote"]!.ToString()).OrderBy(Numero).ToList();
        Check(producidos.Count == 2 && producidos.All(x => x.StartsWith("LOT-")) && Numero(producidos[1]) == Numero(producidos[0]) + 1 && Numero(producidos[0]) > Numero(cb),
            $"Los lotes de una producción se numeran solos y sin repetirse ({string.Join(", ", producidos)})");

        var entregas = await Ok("GET", $"entregas?pedidoId={p1}");
        var pedidos = (await Ok("GET", $"pedidos?ids={p1},{p2}&tamanoPagina=100"))["elementos"]!.AsArray();
        Check(entregas["elementos"]!.AsArray().Count == 0 && pedidos.Count == 2 && (await Ok("GET", $"pagos?id={Id(primero)}"))["elementos"]!.AsArray().Count == 1,
            "La web puede pedir solo los registros que muestra (por id) en lugar de la lista completa");

        if (servidor)
        {
            // Varias personas vendiendo al mismo tiempo: la base puede cancelar una transacción por interbloqueo; la API la repite sola.
            var tareas = Enumerable.Range(0, 6).Select(_ => Llamar("POST", "ventas-rapidas", new
            {
                clienteId = cliente, modalidad = "CONTADO", lineas = new[] { new { productoId = lomo, cantidad = 1m } }, pago = new { importe = 10m, medio = "Efectivo" }
            })).ToList();
            var estados = (await Task.WhenAll(tareas)).Select(x => x.Estado).ToList();
            var codigos = (await Task.WhenAll(tareas)).Select(x => x.Json?["pedido"]?.ToString()).Distinct().Count();
            Check(estados.All(x => x == 201) && codigos == 6, "Seis ventas directas al mismo tiempo se registran todas, cada una con su número");
        }
    }

    // ---------- G · Venta en mostrador, nota de venta al contado y al crédito, tipos de cliente y portal ----------

    private static async Task MostradorYClientes()
    {
        var cliente = await Cliente("Cliente S6 mostrador");
        var costilla = await Producto("Costilla mostrador S6", "kg", 50);
        await Stock(costilla, 6, "kg", 9);
        async Task<decimal> Fisico() => Dec((await Ok("GET", $"disponibilidad?productoId={costilla}")).AsArray().Single()!["fisico"]);
        async Task<int> Pedidos() => (await Ok("GET", $"pedidos?clienteId={cliente}&tamanoPagina=100"))["elementos"]!.AsArray().Count;
        object Venta(decimal kg, string modalidad = "CONTADO", object? pago = null, object? garantia = null, DateTime? vence = null, bool lleva = true) =>
            new { clienteId = cliente, lineas = new[] { new { productoId = costilla, cantidad = kg } }, modalidad, pago, garantia, vencimiento = vence, seLlevaAhora = lleva };

        var contado = await Ok("POST", "ventas-rapidas", Venta(2, pago: new { importe = 0m, medio = "Efectivo", todo = true }));
        var nota = await Ok("GET", $"pedidos/{contado["pedidoId"]}/nota-venta");
        var entrega = (await Ok("GET", $"entregas?pedidoId={contado["pedidoId"]}"))["elementos"]!.AsArray().Single()!;
        Check(contado["notaVenta"]!.ToString() == nota["codigo"]!.ToString() && nota["condicion"]!.ToString() == "CONTADO"
            && Dec(nota["pagadoAlEmitir"]) == 100 && Dec(nota["saldoAlEmitir"]) == 0 && Dec(contado["pagado"]) == 100
            && entrega["estado"]!.ToString() == "ENTREGADA" && entrega["modalidad"]!.ToString() == "RETIRO_LOCAL" && await Fisico() == 4,
            $"Venta de mostrador al contado: paga todo, se lleva el producto y la nota {nota["codigo"]} sale en el acto (sale de la cámara)");

        var antes = await Pedidos();
        var falta = await Llamar("POST", "ventas-rapidas", Venta(9, pago: new { importe = 0m, medio = "Efectivo", todo = true }));
        Check(falta.Estado == 409 && falta.Json?["codigo"]?.ToString() == "FALTA_STOCK" && falta.Json?["mensaje"]?.ToString().Contains("5 kg") == true
            && await Pedidos() == antes && await Fisico() == 4,
            "Si no hay en cámara todo lo que se lleva, se rechaza diciendo cuánto falta y no queda nada registrado");
        Check(await Codigo("POST", "ventas-rapidas", Venta(1, pago: new { importe = 20m, medio = "Efectivo" })) == "PAGO_PENDIENTE" && await Pedidos() == antes,
            "Al contado no se lleva el producto sin pagar todo");

        var credito = await Ok("POST", "ventas-rapidas", Venta(2, "CREDITO_ACORDADO", new { importe = 30m, medio = "Efectivo" },
            new { tipo = "PAGARE", importe = 30m, descripcion = "Pagaré de prueba" }, DateTime.UtcNow.AddDays(15)));
        var notaCredito = await Ok("GET", $"pedidos/{credito["pedidoId"]}/nota-venta");
        Check(notaCredito["condicion"]!.ToString() == "CREDITO_ACORDADO" && Dec(notaCredito["total"]) == 100 && Dec(notaCredito["pagadoAlEmitir"]) == 30
            && Dec(notaCredito["saldoAlEmitir"]) == 70 && notaCredito["vencimiento"] is not null && await Fisico() == 2,
            "Venta al crédito de mostrador: la nota sale al entregar con Bs 100, a cuenta Bs 30, saldo a crédito Bs 70 y su vencimiento");
        var pdf = await Llamar("GET", $"notas-venta/{Id(notaCredito)}/pdf");
        Check(pdf.Estado == 200, "La nota al crédito se imprime (con el reconocimiento de la deuda para la firma del cliente)");
        var sinLlevar = await Ok("POST", "ventas-rapidas", Venta(1, pago: new { importe = 10m, medio = "Efectivo" }, lleva: false));
        Check(sinLlevar["notaVenta"] is null && (await Llamar("GET", $"pedidos/{sinLlevar["pedidoId"]}/nota-venta")).Estado == 404,
            "Si se entrega después, la nota todavía no existe: sale al entregar");
        var pagado = await Cliente("Cliente S6 mostrador pagado");
        await Ok("POST", "ventas-rapidas", new { clienteId = pagado, lineas = new[] { new { productoId = costilla, cantidad = 1m } }, modalidad = "CONTADO",
            pago = new { importe = 0m, medio = "Efectivo", todo = true }, seLlevaAhora = true });
        var abierto = await Codigo("POST", $"clientes/{cliente}/desactivar");
        Check((await Llamar("POST", $"clientes/{pagado}/desactivar")).Estado == 204 && abierto is "CLIENTE_CON_PEDIDOS" or "CLIENTE_CON_SALDO",
            "Un pedido pagado y entregado ya no está abierto: el cliente se puede desactivar; con un pedido por entregar o saldo, no");

        // Tipos de cliente: catálogo editable.
        var tipos = (await Ok("GET", "tipos-cliente")).AsArray();
        Check(tipos.Any(x => x!["nombre"]!.ToString() == "Consumidor final") && tipos.Any(x => x!["nombre"]!.ToString() == "Restaurante"),
            "Los tipos de cliente vienen en un catálogo (Consumidor final, Restaurante…)");
        var nombreTipo = "Panadería S6 " + secuencia;
        var tipo = Id(await Ok("POST", "tipos-cliente", new { nombre = nombreTipo, descripcion = "Panaderías que hacen empanadas de cerdo" }));
        var panaderia = Id(await Ok("POST", "clientes", new { nombre = "Panadería La Espiga S6", tipo = nombreTipo, telefono = "+591 711-22334",
            direccion = "", identificacionFiscal = "", tipoDocumento = "SIN_ESPECIFICAR", condicionHabitual = "CONTADO", observaciones = "", correo = "espiga@prueba.local" }));
        Check(await Codigo("POST", "clientes", new { nombre = "Tipo inventado", tipo = "Marciano", telefono = "70000000", direccion = "", identificacionFiscal = "",
                condicionHabitual = "CONTADO", observaciones = "" }) == "TIPO_CLIENTE_INVALIDO"
            && await Codigo("POST", "tipos-cliente", new { nombre = nombreTipo.ToUpperInvariant(), descripcion = "" }) == "TIPO_DUPLICADO",
            "Se agrega un tipo nuevo y se usa; un tipo que no está en el catálogo o repetido se rechaza");
        await Ok("PUT", $"tipos-cliente/{tipo}", new { nombre = nombreTipo + " y pastelería", descripcion = "" });
        var ficha = await Ok("GET", $"clientes/{panaderia}");
        var restaurantes = (await Ok("GET", "tipos-cliente")).AsArray().Single(x => x!["nombre"]!.ToString() == "Restaurante")!;
        Check(ficha["tipo"]!.ToString() == nombreTipo + " y pastelería" && ficha["correo"]!.ToString() == "espiga@prueba.local"
            && Dec(restaurantes["vendidoUltimoAnio"]) > 0 && Dec(restaurantes["participacion"]) > 0,
            "Renombrar un tipo actualiza a sus clientes; cada tipo muestra cuánto se le vendió y su parte del total");

        // Portal: el cliente que registró el personal termina su registro con su teléfono y un código.
        Check(ficha["cuentaPortal"] is null, "Un cliente registrado en el local todavía no tiene cuenta en el portal");
        var invitacion = await Ok("POST", $"clientes/{panaderia}/invitacion-portal");
        var codigo = invitacion["codigo"]!.ToString();
        object Activar(string cod, string login, string telefono = "71122334") =>
            new { telefono, codigo = cod, login, correo = login + "@prueba.local", clave = "Panaderia-S6-2026!" };
        var errado = await Llamar("POST", "auth/activar-cliente", Activar("ZZZZ-ZZZZ", "espiga.s6"));
        var otroTelefono = await Llamar("POST", "auth/activar-cliente", Activar(codigo, "espiga.s6", "79999999"));
        Check(codigo.Length == 9 && errado.Json?["codigo"]?.ToString() == "ACTIVACION_INVALIDA" && otroTelefono.Json?["codigo"]?.ToString() == "ACTIVACION_INVALIDA"
            && errado.Json?["mensaje"]?.ToString() == otroTelefono.Json?["mensaje"]?.ToString(),
            "Con un código o un teléfono que no coinciden no se activa, y el mensaje no revela cuál falló");
        var activada = await Llamar("POST", "auth/activar-cliente", Activar(codigo.ToLowerInvariant().Replace("-", " "), "espiga.s6", "+591 711 22334"));
        var sesion = (await Ok("POST", "auth/login", new { login = "espiga.s6", clave = "Panaderia-S6-2026!" }))["token"]!.ToString();
        await Ok("POST", "ventas-rapidas", new { clienteId = panaderia, lineas = new[] { new { productoId = costilla, cantidad = 1m } },
            modalidad = "CONTADO", seLlevaAhora = false });
        var suyos = (await Ok("GET", "pedidos?tamanoPagina=100", sesion: sesion))["elementos"]!.AsArray();
        Check(activada.Estado == 201 && suyos.Count == 1 && (await Ok("GET", $"clientes/{panaderia}"))["cuentaPortal"]!.ToString() == "espiga.s6",
            "Con su teléfono (escrito como sea) y el código, el cliente activa su cuenta, entra y ve sus pedidos");
        Check(await Codigo("POST", "auth/activar-cliente", Activar(codigo, "espiga.otra")) == "ACTIVACION_INVALIDA"
            && await Codigo("POST", $"clientes/{panaderia}/invitacion-portal") == "CLIENTE_CON_CUENTA",
            "El código sirve una sola vez y no se invita a quien ya tiene cuenta");

        var otro = Id(await Ok("POST", "clientes", new { nombre = "Pensión S6 intentos", tipo = "Pensión", telefono = "72233445", direccion = "", identificacionFiscal = "",
            tipoDocumento = "SIN_ESPECIFICAR", condicionHabitual = "CONTADO", observaciones = "" }));
        var bueno = (await Ok("POST", $"clientes/{otro}/invitacion-portal"))["codigo"]!.ToString();
        for (var i = 0; i < 5; i++)
            await Llamar("POST", "auth/activar-cliente", Activar("AAAA-AAA" + i, "pension.s6", "72233445"));
        Check(await Codigo("POST", "auth/activar-cliente", Activar(bueno, "pension.s6", "72233445")) == "ACTIVACION_INVALIDA",
            "Tras 5 intentos fallidos el código se anula: hay que pedir uno nuevo");
    }

    /// <summary>Sprint 6 · Código de seguimiento por pedido y su página pública (sin sesión).</summary>
    private static async Task Seguimiento()
    {
        var cliente = await Cliente("Cliente S6 seguimiento");
        var lomo = await Producto("Lomo seguimiento S6", "kg", 60);
        await Stock(lomo, 5, "kg", 9);
        object Venta(bool lleva) => new { clienteId = cliente, lineas = new[] { new { productoId = lomo, cantidad = 1m } }, modalidad = "CONTADO",
            pago = new { importe = 0m, medio = "Efectivo", todo = true }, seLlevaAhora = lleva };

        var porRecoger = await Ok("POST", "ventas-rapidas", Venta(false));
        var entregado = await Ok("POST", "ventas-rapidas", Venta(true));
        var pedido = await Ok("GET", $"pedidos/{porRecoger["pedidoId"]}");
        var codigo = pedido["codigoSeguimiento"]!.ToString();
        var otro = (await Ok("GET", $"pedidos/{entregado["pedidoId"]}"))["codigoSeguimiento"]!.ToString();
        Check(codigo.Length == 16 && otro.Length == 16 && codigo != otro && !codigo.Contains("PED"),
            $"Cada pedido nace con su código de seguimiento de 16 caracteres al azar ({codigo}), distinto del número correlativo");

        var (estado, json) = await Llamar("GET", $"seguimiento/{codigo}");
        var pasos = json!["pasos"]!.AsArray();
        string Clave(int i) => pasos[i]!["clave"]!.ToString();
        string Estado(int i) => pasos[i]!["estado"]!.ToString();
        Check(estado == 200 && json["pedido"]!.ToString() == pedido["codigo"]!.ToString() && Clave(0) == "CONFIRMADO" && Estado(0) == "HECHO"
            && Clave(1) == "PREPARACION" && Estado(1) == "ACTUAL" && pasos.Skip(2).All(x => x!["estado"]!.ToString() == "PENDIENTE")
            && json["estado"]!.ToString() == "En preparación",
            "La página de seguimiento se abre sin iniciar sesión y muestra la barra de estado: confirmado, en preparación (actual) y lo que falta");
        var texto = json.ToJsonString();
        Check(!texto.Contains("precio", StringComparison.OrdinalIgnoreCase) && !texto.Contains("total", StringComparison.OrdinalIgnoreCase)
            && !texto.Contains("telefono", StringComparison.OrdinalIgnoreCase) && !texto.Contains("direccion", StringComparison.OrdinalIgnoreCase)
            && json["lineas"]!.AsArray().Count == 1,
            "La página pública muestra qué se pidió, pero no precios, teléfono ni dirección");

        var hecho = (await Ok("GET", $"seguimiento/{string.Join("-", otro.ToLowerInvariant().Chunk(4).Select(x => new string(x)))}"))["pasos"]!.AsArray();
        Check(hecho.All(x => x!["estado"]!.ToString() == "HECHO") && hecho.Last()!["clave"]!.ToString() == "ENTREGADO"
            && hecho.Any(x => x!["clave"]!.ToString() == "LISTO"),
            "La venta que se lleva en el acto aparece entregada; el código se acepta en minúsculas o con guion");
        Check((await Llamar("GET", "seguimiento/ABCDEFGHJKLMNPQR")).Json?["codigo"]?.ToString() == "NO_ENCONTRADO"
            && (await Llamar("GET", "seguimiento/" + codigo[..8])).Estado == 404
            && (await Llamar("GET", "seguimiento/" + pedido["codigo"])).Estado == 404,
            "Un código inexistente, la mitad de un código o el número correlativo del pedido no muestran nada");

        var ahora = DateTime.UtcNow;
        var reparto = SGCP.Api.Controllers.SeguimientoController.Pasos(ahora, EstadoComercial.CONFIRMADO, true, ModalidadEntrega.DOMICILIO,
            EstadoEntrega.DESPACHADA, ahora, ahora, null);
        Check(string.Join(",", reparto.Select(x => x.Clave)) == "CONFIRMADO,PREPARACION,PREPARADO,EN_CAMINO,ENTREGADO"
            && reparto[3].Estado == "ACTUAL" && reparto[4].Estado == "PENDIENTE",
            "A domicilio la barra pasa por Preparado y En camino antes de Entregado");
        Check(SGCP.Api.Comun.CodigoSeguimiento.Valido("ABCDEFGHJK") && !SGCP.Api.Comun.CodigoSeguimiento.Valido("ABCDEFGHJ")
            && !SGCP.Api.Comun.CodigoSeguimiento.Valido(new string('A', 17)) && SGCP.Api.Comun.CodigoSeguimiento.Normalizar("ab2c-de3f o0 i1") == "AB2CDE3F",
            "Los códigos de 10 caracteres de los primeros pedidos siguen valiendo; se ignoran guiones, espacios y las letras que se confunden");

        // QR del seguimiento en la nota de venta y «Avisar al cliente» desde Entregas.
        var notaQr = await Ok("GET", $"pedidos/{entregado["pedidoId"]}/nota-venta");
        var pdfQr = await Llamar("GET", $"notas-venta/{Id(notaQr)}/pdf");
        Check(notaQr["codigoSeguimiento"]?.ToString() == otro && pdfQr.Estado == 200,
            "La nota de venta trae el código de seguimiento del pedido y su PDF se emite con el QR");
        var entregaAviso = (await Ok("GET", $"entregas?pedidoId={entregado["pedidoId"]}"))["elementos"]!.AsArray().Single()!;
        Check(entregaAviso["codigoSeguimiento"]?.ToString() == otro && entregaAviso["clienteId"]?.ToString() == cliente,
            "Cada entrega trae el código de seguimiento: quien prepara o despacha avisa al cliente sin consultar pedidos");
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Recuperacion:UrlWeb"] = "https://sgcp.bo/" }).Build();
        var enlace = SGCP.Api.Comun.CodigoSeguimiento.Enlace(config, "7KQ2MX9PRDTA4HZW");
        var matriz = SGCP.Api.Comun.CodigoQr.Matriz(enlace);
        bool Buscador(int fila, int columna) => Enumerable.Range(0, 7).All(i => matriz[fila, columna + i] && matriz[fila + 6, columna + i] && matriz[fila + i, columna] && matriz[fila + i, columna + 6]);
        var lado = matriz.GetLength(0);
        Check(enlace == "https://sgcp.bo/Seguimiento/7KQ2MX9PRDTA4HZW" && SGCP.Api.Comun.CodigoSeguimiento.Mostrar("7KQ2MX9PRDTA4HZW") == "7KQ2-MX9P-RDTA-4HZW"
            && lado >= 21 && (lado - 17) % 4 == 0 && Buscador(0, 0) && Buscador(0, lado - 7) && Buscador(lado - 7, 0) && !matriz[7, 7],
            "El QR lleva el enlace público de seguimiento (dirección web configurada) con sus tres marcas de esquina");

        // Venta directa a quien compra por primera vez: se registra en la misma venta.
        var telefono = "7" + Random.Shared.Next(1000000, 9999999);
        object Nuevo(string nombre, string tel) => new { nombre, tipo = "Consumidor final", telefono = tel, condicionHabitual = "CONTADO" };
        int Clientes(JsonNode lista) => lista["elementos"]!.AsArray().Count;
        var antes = Clientes(await Ok("GET", $"clientes?busqueda={telefono}&tamanoPagina=100"));
        var sinStock = await Codigo("POST", "ventas-rapidas", new { clienteNuevo = Nuevo("Juana Primera Vez S6", telefono),
            lineas = new[] { new { productoId = lomo, cantidad = 50m } }, modalidad = "CONTADO", pago = new { importe = 0m, medio = "Efectivo", todo = true }, seLlevaAhora = true });
        Check(sinStock == "FALTA_STOCK" && Clientes(await Ok("GET", $"clientes?busqueda={telefono}&tamanoPagina=100")) == antes,
            "Si la venta directa no se puede hacer, el cliente nuevo tampoco queda registrado (todo o nada)");
        var primera = await Ok("POST", "ventas-rapidas", new { clienteNuevo = Nuevo("Juana Primera Vez S6", telefono),
            lineas = new[] { new { productoId = lomo, cantidad = 1m } }, modalidad = "CONTADO", pago = new { importe = 0m, medio = "Efectivo", todo = true }, seLlevaAhora = true });
        var juana = await Ok("GET", $"clientes/{primera["clienteId"]}");
        Check(juana["nombre"]!.ToString() == "Juana Primera Vez S6" && juana["tipo"]!.ToString() == "Consumidor final" && primera["notaVenta"] is not null
            && primera["codigoSeguimiento"]!.ToString().Length == 16,
            "Venta directa a un cliente que llega por primera vez: se registra con nombre, teléfono y tipo en la misma venta, sale su nota y su código de seguimiento");
        Check(await Codigo("POST", "ventas-rapidas", new { clienteNuevo = Nuevo("Juana otra vez", "+591 " + telefono),
                lineas = new[] { new { productoId = lomo, cantidad = 1m } }, modalidad = "CONTADO" }) == "CLIENTE_YA_REGISTRADO"
            && await Codigo("POST", "ventas-rapidas", new { lineas = new[] { new { productoId = lomo, cantidad = 1m } }, modalidad = "CONTADO" }) == "CLIENTE_REQUERIDO"
            && await Codigo("POST", "ventas-rapidas", new { clienteId = cliente, clienteNuevo = Nuevo("Doble", "79999991"),
                lineas = new[] { new { productoId = lomo, cantidad = 1m } }, modalidad = "CONTADO" }) == "VENTA_INVALIDA",
            "Si su teléfono ya está registrado, se pide elegirlo de la lista; sin cliente, o con los dos, se rechaza");
    }

    /// <summary>Sprint 6 · QR del producto (vista pública), trazabilidad del lote y del producto, y buscador, cada uno con sus permisos.</summary>
    /// <summary>Stock mínimo: el producto aparece en «Stock bajo» y en el tablero cuando su disponible baja del mínimo.</summary>
    private static async Task StockMinimo()
    {
        var lomo = await Producto("Lomo con mínimo S6", "kg", 60);
        await Stock(lomo, 6, "kg", 9);
        var pierna = await Producto("Pierna agotada S6", "kg", 38);
        await Ok("PUT", $"productos/{lomo}/stock-minimo", new { stockMinimo = 10m });
        await Ok("PUT", $"productos/{pierna}/stock-minimo", new { stockMinimo = 5m });
        JsonNode? Fila(JsonArray lista, string id) => lista.FirstOrDefault(x => x!["productoId"]!.ToString() == id);
        var bajo = (await Ok("GET", "inventario/stock-bajo")).AsArray();
        var deLomo = Fila(bajo, lomo);
        var dePierna = Fila(bajo, pierna);
        Check(Dec((await Ok("GET", $"productos/{lomo}"))["stockMinimo"]) == 10 && deLomo is not null && Dec(deLomo["disponible"]) == 6 && Dec(deLomo["falta"]) == 4
            && !deLomo["agotado"]!.GetValue<bool>() && dePierna is not null && dePierna["agotado"]!.GetValue<bool>()
            && bajo.IndexOf(dePierna) < bajo.IndexOf(deLomo),
            "Con 6 kg y un mínimo de 10 el producto aparece en «Stock bajo» con lo que falta; el agotado va primero");
        var alertas = (await Ok("GET", "tablero"))["alertas"]!.AsArray().Where(x => x!["tipo"]!.ToString() == "STOCK_BAJO").ToArray();
        Check(alertas.Length > 0 && alertas.All(x => x!["ruta"]!.ToString() == "/Almacen/StockBajo")
            && alertas.Any(x => x!["titulo"]!.ToString().Contains("Pierna agotada S6") || x!["titulo"]!.ToString().Contains("productos más")),
            "El tablero avisa del stock bajo y lleva a la lista");
        var almacen = await Sesion("ALMACEN", "s6.almacen.minimo");
        var ventas = await Sesion("VENTAS", "s6.ventas.minimo");
        await Ok("PUT", $"productos/{lomo}/stock-minimo", new { stockMinimo = 5m }, sesion: almacen);
        var sinLomo = Fila((await Ok("GET", "inventario/stock-bajo")).AsArray(), lomo) is null;
        await Ok("PUT", $"productos/{pierna}/stock-minimo", new { stockMinimo = (decimal?)null }, sesion: almacen);
        Check(sinLomo && Fila((await Ok("GET", "inventario/stock-bajo")).AsArray(), pierna) is null
            && (await Ok("GET", $"productos/{pierna}"))["stockMinimo"] is null,
            "Almacén cambia el mínimo: con 5 kg el lomo deja de avisar, y sin mínimo la pierna tampoco");
        Check((await Llamar("PUT", $"productos/{lomo}/stock-minimo", new { stockMinimo = 3m }, sesion: ventas)).Estado == 403
            && (await Llamar("GET", "inventario/stock-bajo", sesion: ventas)).Estado == 403
            && (await Llamar("PUT", $"productos/{lomo}/stock-minimo", new { stockMinimo = -1m })).Estado == 400,
            "Ventas no cambia mínimos ni ve el stock bajo; un mínimo negativo se rechaza");
    }

    /// <summary>Sube una foto como lo hace la web: multipart, campo «archivo».</summary>
    private static async Task<(int Estado, JsonNode? Json)> SubirFoto(string producto, byte[] datos, string? sesion = null, bool anonimo = false)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, $"productos/{producto}/fotos");
        // El cliente de prueba puede traer una sesión por defecto: «anónimo» manda un token que no vale.
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", anonimo ? "sin-sesion" : sesion ?? token);
        var contenido = new MultipartFormDataContent();
        var archivo = new ByteArrayContent(datos);
        archivo.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        contenido.Add(archivo, "archivo", "foto.bin");
        req.Content = contenido;
        using var res = await http.SendAsync(req);
        var texto = await res.Content.ReadAsStringAsync();
        if ((int)res.StatusCode >= 500)
            throw new Exception($"S6 subir foto: {texto}");
        return ((int)res.StatusCode, texto.TrimStart().StartsWith('{') ? JsonNode.Parse(texto) : null);
    }

    private static async Task FotosYCatalogo()
    {
        byte[] Png(int relleno) => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. Enumerable.Repeat((byte)relleno, 64)];
        byte[] Jpeg(int relleno) => [0xFF, 0xD8, 0xFF, 0xE0, .. Enumerable.Repeat((byte)relleno, 64)];
        var costilla = await Producto("Costilla con fotos S6", "kg", 45);
        await Stock(costilla, 8, "kg", 9);
        var (estado1, primera) = await SubirFoto(costilla, Png(1));
        var (estado2, segunda) = await SubirFoto(costilla, Jpeg(2));
        var lista = (await Ok("GET", $"productos/{costilla}/fotos")).AsArray();
        Check(estado1 == 201 && estado2 == 201 && lista.Count == 2 && lista[0]!["id"]!.ToString() == primera!["id"]!.ToString()
            && lista[0]!["tipo"]!.ToString() == "image/png" && lista[1]!["tipo"]!.ToString() == "image/jpeg" && lista[1]!["tamano"]!.GetValue<int>() == 68,
            "Catálogo sube fotos JPG o PNG al producto; la primera queda de portada");

        string? Codigo((int Estado, JsonNode? Json) r) => r.Estado == 409 ? r.Json?["codigo"]?.ToString() : null;
        var invalida = Codigo(await SubirFoto(costilla, "esto no es una foto"u8.ToArray()));
        var vacia = Codigo(await SubirFoto(costilla, []));
        var grande = Codigo(await SubirFoto(costilla, [0xFF, 0xD8, 0xFF, .. new byte[3 * 1024 * 1024]]));
        for (var i = 3; i <= 6; i++)
            await SubirFoto(costilla, Png(i));
        var septima = Codigo(await SubirFoto(costilla, Png(7)));
        Check(invalida == "FOTO_INVALIDA" && vacia == "FOTO_VACIA" && grande == "FOTO_GRANDE" && septima == "FOTOS_COMPLETAS"
            && (await Ok("GET", $"productos/{costilla}/fotos")).AsArray().Count == 6,
            "Se rechaza lo que no es foto, el archivo vacío, la foto de más de 3 MB y la séptima foto");

        using (var req = new HttpRequestMessage(HttpMethod.Get, $"fotos/{primera!["id"]}"))
        using (var res = await http.SendAsync(req))
        {
            var bytes = await res.Content.ReadAsByteArrayAsync();
            Check((int)res.StatusCode == 200 && res.Content.Headers.ContentType?.MediaType == "image/png" && bytes.SequenceEqual(Png(1))
                && res.Headers.CacheControl?.Public == true && res.Headers.CacheControl.ToString().Contains("immutable"),
                "La foto se ve sin iniciar sesión y se guarda en caché: su dirección no cambia");
        }

        await Ok("PUT", $"productos/{costilla}/fotos/orden", new { ids = new[] { segunda!["id"]!.ToString() } });
        var publico = (await Ok("GET", "catalogo-publico")).AsArray();
        var enTienda = publico.FirstOrDefault(x => x!["id"]!.ToString() == costilla);
        Check(enTienda is not null && enTienda["fotos"]!.AsArray().Count == 6 && enTienda["fotos"]![0]!.ToString() == segunda["id"]!.ToString()
            && enTienda["disponible"]!.GetValue<bool>() && Dec(enTienda["precio"]) == 45 && enTienda["clasificacionId"]!.ToString() == clasificacion,
            "La tienda pública lista el producto con su precio base, si hay hoy y sus fotos, con la portada elegida primero");

        var insumos = Id(await Ok("POST", "clasificaciones", new { codigo = "S6INS", nombre = "Insumos S6", familia = "INSUMO", descripcion = "No se vende" }));
        var tripa = Id(await Ok("POST", "productos", new { codigo = "S6P" + ++secuencia, nombre = "Tripa natural S6", presentacion = "Rollo", unidadVenta = "unidad",
            descripcion = "", clasificacionProductoId = insumos }));
        var inactivo = await Producto("Producto retirado S6", "kg", 20);
        await Ok("POST", $"productos/{inactivo}/estado", new { activo = false });
        using (var req = new HttpRequestMessage(HttpMethod.Get, "catalogo-publico"))
        using (var res = await http.SendAsync(req))
        {
            var texto = await res.Content.ReadAsStringAsync();
            var anonimo = JsonNode.Parse(texto)!.AsArray();
            Check((int)res.StatusCode == 200 && anonimo.Any(x => x!["id"]!.ToString() == costilla) && anonimo.All(x => x!["id"]!.ToString() != tripa)
                && anonimo.All(x => x!["id"]!.ToString() != inactivo) && !texto.Contains("costo", StringComparison.OrdinalIgnoreCase)
                && !texto.Contains("reserv", StringComparison.OrdinalIgnoreCase),
                "La tienda se ve sin cuenta y no muestra insumos, productos inactivos, costos ni reservas");
        }

        await Ok("DELETE", $"productos/{costilla}/fotos/{primera["id"]}");
        var (estadoBorrada, _) = await Llamar("GET", $"fotos/{primera["id"]}");
        var ventas = await Sesion("VENTAS", "s6.ventas.fotos");
        var quedan = (await Ok("GET", $"productos/{costilla}/fotos")).AsArray().Count;
        var subeVentas = (await SubirFoto(costilla, Png(9), sesion: ventas)).Estado;
        var subeAnonimo = (await SubirFoto(costilla, Png(9), anonimo: true)).Estado;
        var quitaVentas = (await Llamar("DELETE", $"productos/{costilla}/fotos/{segunda["id"]}", sesion: ventas)).Estado;
        Check(estadoBorrada == 404 && quedan == 5 && subeVentas == 403 && subeAnonimo == 401 && quitaVentas == 403,
            "Quitar una foto la borra; solo quien administra el catálogo sube o quita fotos, y sin sesión no se sube nada");
    }

    private static async Task PromocionesYAtencion()
    {
        var hoy = DateTime.UtcNow;
        var ventas = await Sesion("VENTAS", "s6.ventas.promo");
        var almacen = await Sesion("ALMACEN", "s6.almacen.promo");
        var lomo = await Producto("Lomo en oferta S6", "kg", 60);
        var arroz = await Producto("Costilla sin oferta S6", "kg", 40);
        await Stock(lomo, 30, "kg", 9);
        await Stock(arroz, 30, "kg", 9);
        object Oferta(string producto, decimal porcentaje) => new { tipo = "OFERTA", nombre = "Oferta de prueba S6", productoId = producto, porcentaje, desde = hoy.AddDays(-1), hasta = hoy.AddDays(5) };
        object Cupon(string codigo, decimal porcentaje, int? usos) => new { tipo = "CUPON", nombre = "Cupón de prueba S6", codigo, porcentaje, desde = hoy.AddDays(-1), hasta = hoy.AddDays(5), usosMaximos = usos };

        Check((await Llamar("POST", "promociones", Oferta(lomo, 10), ventas)).Estado == 403 && (await Llamar("GET", "promociones", sesion: ventas)).Estado == 200
            && (await Llamar("GET", "promociones", sesion: almacen)).Estado == 403
            && await Codigo("POST", "promociones", new { tipo = "OFERTA", nombre = "Al revés", productoId = lomo, porcentaje = 10m, desde = hoy, hasta = hoy.AddDays(-1) }) == "FECHAS_INVALIDAS"
            && await Codigo("POST", "promociones", Cupon("con espacio", 10, null)) == "CODIGO_INVALIDO"
            && await Codigo("POST", "promociones", new { tipo = "OFERTA", nombre = "Sin producto", porcentaje = 10m, desde = hoy, hasta = hoy.AddDays(2) }) == "PRODUCTO_REQUERIDO"
            && await Codigo("POST", "promociones", Oferta(lomo, 95)) is not null,
            "Las promociones las ve Ventas y las crea quien administra costos; fechas, código, producto y porcentaje se validan");

        var oferta = Id(await Ok("POST", "promociones", Oferta(lomo, 10)));
        var enTienda = (await Ok("GET", $"catalogo-publico/{lomo}"))["oferta"];
        var cupon = "S6CUPON" + Random.Shared.Next(1000, 9999);
        await Ok("POST", "promociones", Cupon(cupon, 20, 1));
        Check(enTienda is not null && Dec(enTienda["porcentaje"]) == 10 && Dec((await Ok("GET", $"catalogo-publico/{lomo}"))["precio"]) == 60
            && (await Ok("GET", $"catalogo-publico/{arroz}"))["oferta"] is null
            && await Codigo("POST", "promociones", Cupon(cupon.ToLowerInvariant(), 5, null)) == "CODIGO_REPETIDO"
            && Dec((await Ok("GET", $"promociones/cupon/{cupon.ToLowerInvariant()}", sesion: ventas))["porcentaje"]) == 20,
            "La oferta se ve en la tienda junto al precio base; el código del cupón no se repite y se revisa sin importar mayúsculas");

        async Task<JsonNode> PedidoCon(string cliente, string? codigoCupon, params (string Producto, decimal Cantidad, decimal Precio)[] lineas)
        {
            var cot = Id(await Ok("POST", "cotizaciones", new
            {
                clienteId = cliente, canal = "WHATSAPP", vigenteHasta = DateTime.UtcNow.AddDays(2), cupon = codigoCupon,
                detalles = lineas.Select(l => new { productoId = l.Producto, cantidad = l.Cantidad, unidad = "kg", precioUnitario = l.Precio }).ToArray()
            }));
            await Ok("POST", $"cotizaciones/{cot}/presentar");
            await Ok("POST", $"cotizaciones/{cot}/aceptar");
            return await Ok("POST", "pedidos", new { cotizacionId = cot, fechaComprometida = DateTime.UtcNow.AddDays(1), condicionPago = "CONTADO" });
        }
        async Task<JsonNode?> Ajuste(JsonNode pedido) => (await Ok("GET", $"cargos?pedidoId={Id(pedido)}"))["elementos"]!.AsArray()
            .SingleOrDefault(x => x!["tipo"]!.ToString() == "AJUSTE" && !x["anulado"]!.GetValue<bool>());

        var clienteOferta = await Cliente("Cliente S6 ofertas");
        var conOferta = await PedidoCon(clienteOferta, null, (lomo, 2, 60), (arroz, 3, 40));
        var ajusteOferta = await Ajuste(conOferta);
        Check(conOferta["descuento"]!["tipo"]!.ToString() == "OFERTAS" && Dec(ajusteOferta!["importe"]) == -12 && ajusteOferta["concepto"]!.ToString().StartsWith("Ofertas")
            && Dec((await Ok("GET", $"saldos?pedidoId={Id(conOferta)}"))["total"]) == 228,
            "Pedido de lomo en oferta (Bs 120 al 10 %) y costilla sin oferta (Bs 120): descuenta Bs 12 solo del lomo y debe Bs 228");

        var clienteCupon = await Cliente("Cliente S6 cupón");
        var conCupon = await PedidoCon(clienteCupon, cupon, (lomo, 2, 60), (arroz, 3, 40));
        var ajusteCupon = await Ajuste(conCupon);
        var usos = (await Ok("GET", "promociones")).AsArray().Single(x => x!["codigo"]?.ToString() == cupon)!;
        Check(conCupon["descuento"]!["tipo"]!.ToString() == "CUPON" && Dec(ajusteCupon!["importe"]) == -48 && ajusteCupon["concepto"]!.ToString().StartsWith("Cupón " + cupon)
            && usos["usos"]!.GetValue<int>() == 1 && !usos["vigente"]!.GetValue<bool>()
            && (await Llamar("GET", $"promociones/cupon/{cupon}", sesion: ventas)).Estado == 404
            && await Codigo("POST", "cotizaciones", new { clienteId = clienteCupon, canal = "LOCAL", vigenteHasta = DateTime.UtcNow.AddDays(2), cupon,
                detalles = new[] { new { productoId = lomo, cantidad = 1m, unidad = "kg", precioUnitario = 60m } } }) == "CUPON_INVALIDO",
            "Con el cupón del 20 % (Bs 48) contra las ofertas (Bs 12) se aplica solo el cupón; usado una vez, se agota");

        // Fidelización contra cupón: gana el mayor y el cupón que no hizo falta no se gasta.
        var cupon5 = "S6CINCO" + Random.Shared.Next(1000, 9999);
        await Ok("POST", "promociones", Cupon(cupon5, 5, null));
        await Ok("PUT", "fidelidad", new { activa = true, mesesAntiguedad = 0, pedidosMinimos = 1, porcentaje = 10m });
        try
        {
            var fiel = await Cliente("Cliente S6 fiel con cupón");
            await PedidoCon(fiel, null, (arroz, 1, 40));
            var segundo = await PedidoCon(fiel, cupon5, (arroz, 5, 40));
            var ajustes = (await Ok("GET", $"cargos?pedidoId={Id(segundo)}"))["elementos"]!.AsArray().Where(x => x!["tipo"]!.ToString() == "AJUSTE").ToList();
            Check(segundo["descuento"]!["tipo"]!.ToString() == "FIDELIDAD" && Dec(segundo["descuentoFidelidad"]) == 10 && ajustes.Count == 1 && Dec(ajustes[0]!["importe"]) == -20
                && (await Ok("GET", "promociones")).AsArray().Single(x => x!["codigo"]?.ToString() == cupon5)!["usos"]!.GetValue<int>() == 0,
                "Cliente fiel (10 %) que trae un cupón del 5 %: se aplica solo la fidelización y el cupón queda sin usar");
        }
        finally
        {
            await Ok("PUT", "fidelidad", new { activa = true, mesesAntiguedad = 6, pedidosMinimos = 5, porcentaje = 5m });
        }
        await Ok("POST", $"promociones/{oferta}/estado", new { activa = false });
        Check((await Ok("GET", $"catalogo-publico/{lomo}"))["oferta"] is null && Dec((await Ajuste(conOferta))!["importe"]) == -12,
            "Al pausar la oferta deja de verse en la tienda; los pedidos ya confirmados conservan su descuento");

        // Comprador: cupón en su solicitud, «Avísame cuando vuelva» y solicitud de atención.
        var telefono = "6" + Random.Shared.Next(1000000, 9999999);
        var cliente = Id(await Ok("POST", "clientes", new { nombre = "Cliente S6 tienda", tipo = "Restaurante", telefono, direccion = "Calle de prueba",
            identificacionFiscal = "", tipoDocumento = "SIN_ESPECIFICAR", condicionHabitual = "CONTADO", observaciones = "" }));
        var invitacion = (await Ok("POST", $"clientes/{cliente}/invitacion-portal"))["codigo"]!.ToString();
        await Ok("POST", "auth/activar-cliente", new { telefono, codigo = invitacion, login = "tienda.s6", correo = "tienda.s6@prueba.local", clave = "Tienda-S6-2026!" });
        var comprador = (await Ok("POST", "auth/login", new { login = "tienda.s6", clave = "Tienda-S6-2026!" }))["token"]!.ToString();
        var cupon30 = "S6TREINTA" + Random.Shared.Next(1000, 9999);
        await Ok("POST", "promociones", Cupon(cupon30, 30, null));
        var malo = await Codigo("POST", "cotizaciones/solicitudes", new { detalles = new[] { new { productoId = lomo, cantidad = 2m } }, cupon = "NOEXISTE" }, comprador);
        var solicitud = Id(await Ok("POST", "cotizaciones/solicitudes", new { detalles = new[] { new { productoId = lomo, cantidad = 2m } }, cupon = cupon30.ToLowerInvariant() }, comprador));
        Check(malo == "CUPON_INVALIDO" && (await Ok("GET", $"cotizaciones/{solicitud}", sesion: comprador))["cupon"]!.ToString() == cupon30
            && Dec((await Ok("GET", $"promociones/cupon/{cupon30}", sesion: comprador))["porcentaje"]) == 30
            && (await Llamar("GET", "promociones", sesion: comprador)).Estado == 403,
            "El comprador escribe su cupón al pedir: si no vale se le dice; si vale queda en su solicitud. No ve la lista de cupones");

        var agotado = await Producto("Chicharrón agotado S6", "kg", 55);
        var aviso = Id(await Ok("POST", "avisos-disponibilidad", new { productoId = agotado }, comprador));
        var repetido = Id(await Ok("POST", "avisos-disponibilidad", new { productoId = agotado }, comprador));
        JsonNode? Fila(JsonArray lista) => lista.FirstOrDefault(x => x!["id"]!.ToString() == aviso);
        var antes = Fila((await Ok("GET", "avisos-disponibilidad", sesion: ventas)).AsArray());
        Check(aviso == repetido && (await Ok("GET", "avisos-disponibilidad/mios", sesion: comprador)).AsArray().Count == 1
            && antes is not null && !antes["disponibleAhora"]!.GetValue<bool>() && antes["telefono"]!.ToString() == telefono
            && (await Llamar("GET", "avisos-disponibilidad", sesion: almacen)).Estado == 403 && (await Llamar("GET", "avisos-disponibilidad", sesion: comprador)).Estado == 403,
            "«Avísame cuando vuelva»: el comprador lo pide una vez por producto; Ventas lo ve con el teléfono, otros perfiles no");
        await Stock(agotado, 5, "kg", 9);
        var lista = (await Ok("GET", "avisos-disponibilidad", sesion: ventas)).AsArray();
        var despues = Fila(lista)!;
        await Ok("POST", $"avisos-disponibilidad/{aviso}/avisado", sesion: ventas);
        Check(despues["disponibleAhora"]!.GetValue<bool>() && lista[0]!["disponibleAhora"]!.GetValue<bool>()
            && Fila((await Ok("GET", "avisos-disponibilidad", sesion: ventas)).AsArray()) is null
            && (await Ok("GET", "avisos-disponibilidad/mios", sesion: comprador)).AsArray().Single()!["avisadoEn"] is not null,
            "Cuando el producto vuelve, su aviso sube a la lista de «listos para avisar»; al marcarlo avisado sale de pendientes y el comprador lo ve");

        var temaMalo = await Codigo("POST", "atenciones", new { tema = "CHISME", mensaje = "Hola, quiero saber" }, comprador);
        var atencion = Id(await Ok("POST", "atenciones", new { tema = "pedido_grande", mensaje = "Necesito 40 kg de costilla para el sábado", prefiereLlamada = true }, comprador));
        var pendiente = (await Ok("GET", "atenciones?estado=PENDIENTE", sesion: ventas)).AsArray().FirstOrDefault(x => x!["id"]!.ToString() == atencion);
        var sinRespuesta = await Codigo("POST", $"atenciones/{atencion}/atender", new { respuesta = "" }, ventas);
        await Ok("POST", $"atenciones/{atencion}/atender", new { respuesta = "Lo llamamos y quedó la cotización COT del sábado" }, ventas);
        var mia = (await Ok("GET", "atenciones/mias", sesion: comprador)).AsArray().Single()!;
        Check(temaMalo == "TEMA_INVALIDO" && pendiente is not null && pendiente["tema"]!.ToString() == "PEDIDO_GRANDE" && pendiente["prefiereLlamada"]!.GetValue<bool>()
            && pendiente["telefono"]!.ToString() == telefono && sinRespuesta is not null
            && mia["estado"]!.ToString() == "ATENDIDA" && mia["respuesta"]!.ToString().StartsWith("Lo llamamos") && mia["telefono"]!.ToString() == ""
            && await Codigo("POST", $"atenciones/{atencion}/atender", new { respuesta = "Otra vez" }, ventas) == "YA_ATENDIDA"
            && (await Llamar("GET", "atenciones", sesion: almacen)).Estado == 403 && (await Llamar("POST", "atenciones", new { tema = "OTRO", mensaje = "Desde el equipo" }, ventas)).Estado == 403,
            "Solicitud de atención: el comprador elige el tema y si prefiere llamada; Ventas la atiende con una respuesta que el comprador ve, una sola vez");
        await MensajesYNegocio(ventas, almacen, comprador);
        await CuentaDelComprador(ventas, comprador);
    }

    /// <summary>Plantillas de WhatsApp, «Por avisar» con su registro de enviados y «Cómo va tu negocio».</summary>
    private static async Task MensajesYNegocio(string ventas, string almacen, string comprador)
    {
        var plantillas = (await Ok("GET", "mensajes/plantillas", sesion: almacen)).AsArray();
        Check(plantillas.Count == 9 && plantillas.Any(x => x!["clave"]!.ToString() == "PEDIDO_ESTADO" && x["ejemplo"]!.ToString().Contains("María Quispe"))
            && (await Llamar("GET", "mensajes/plantillas", sesion: comprador)).Estado == 403
            && (await Llamar("PUT", "mensajes/plantillas/COBRO_VENCIDO", new { texto = "Hola {cliente}, debes Bs {saldo}." }, almacen)).Estado == 403
            && await Codigo("PUT", "mensajes/plantillas/PEDIDO_ESTADO", new { texto = "Hola {cliente}, tu pedido {pedido} {estado}" }, ventas) == "VARIABLE_REQUERIDA"
            && await Codigo("PUT", "mensajes/plantillas/COBRO_VENCIDO", new { texto = "Hola {cliente}, llama al {telefono}. Saldo {saldo}" }, ventas) == "VARIABLE_DESCONOCIDA"
            && await Codigo("PUT", "mensajes/plantillas/NO_EXISTE", new { texto = "Hola {cliente}, prueba" }, ventas) == "PLANTILLA_INVALIDA",
            "Las plantillas de WhatsApp las lee todo el personal y las cambia quien administra clientes; solo admiten sus variables y no pierden las obligatorias");

        // Un crédito que vence en segundos: su recordatorio usa la plantilla cambiada y sale en «Por avisar».
        var cliente = await Cliente("Cliente S6 mensajes");
        var tocino = await Producto("Tocino S6 mensajes", "kg", 400);
        await Stock(tocino, 20, "kg", 9);
        var vendidoAntes = Dec((await Ok("GET", "negocio", sesion: ventas))["resumen"]!["vendido"]);
        var credito = Id(await Pedido(cliente, [(tocino, 2, "kg", 400)], condicion: "CREDITO_ACORDADO"));
        await Ok("POST", $"pedidos/{credito}/garantias", new { tipo = "CHEQUE", importe = 240m, descripcion = "Cheque de prueba" });
        await Ok("POST", $"pedidos/{credito}/condiciones-pago", new { modalidad = "CREDITO_ACORDADO", importeAutorizado = 800m, vencimiento = DateTime.UtcNow.AddSeconds(2) });
        await Task.Delay(2500);
        var propia = await Ok("PUT", "mensajes/plantillas/COBRO_VENCIDO", new { texto = "Estimado {cliente}: el pedido {pedido} tiene Bs {saldo} vencidos desde el {fecha}. Prueba S6." }, ventas);
        JsonNode? Pendiente(JsonArray lista, string clave, string referencia) => lista.FirstOrDefault(x => x!["clave"]!.ToString() == clave && x["referencia"]!.ToString() == referencia);
        var recordatorio = (await Ok("GET", "recordatorios-cobro", sesion: ventas)).AsArray().Single(x => x!["pedidoId"]!.ToString() == credito)!;
        var porAvisar = Pendiente((await Ok("GET", "mensajes/pendientes", sesion: ventas)).AsArray(), "COBRO_VENCIDO", credito);
        Check(propia["personalizada"]!.GetValue<bool>() && recordatorio["mensaje"]!.ToString().StartsWith("Estimado Cliente S6 mensajes: el pedido") && recordatorio["mensaje"]!.ToString().Contains("Bs 800,00")
            && porAvisar is not null && porAvisar["mensaje"]!.ToString() == recordatorio["mensaje"]!.ToString() && porAvisar["enlaceWhatsApp"]!.ToString().StartsWith("https://wa.me/59170000060?text=Estimado")
            && (await Llamar("GET", "mensajes/pendientes", sesion: almacen)).Estado == 403,
            "El recordatorio de cobro usa el texto que escribió el negocio, y el cobro vencido aparece en «Por avisar» con su enlace de WhatsApp");

        var registro = await Ok("POST", "mensajes/enviados", new { clave = "COBRO_VENCIDO", referencia = credito, clienteId = cliente }, ventas);
        var otraVez = await Ok("POST", "mensajes/enviados", new { clave = "COBRO_VENCIDO", referencia = credito, clienteId = cliente }, ventas);
        var restaurada = await Ok("DELETE", "mensajes/plantillas/COBRO_VENCIDO", sesion: ventas);
        Check(Id(registro) == Id(otraVez) && registro["canal"]!.ToString() == "ENLACE"
            && Pendiente((await Ok("GET", "mensajes/pendientes", sesion: ventas)).AsArray(), "COBRO_VENCIDO", credito) is null
            && !restaurada["personalizada"]!.GetValue<bool>() && (await Ok("GET", "recordatorios-cobro", sesion: ventas)).AsArray()
                .Single(x => x!["pedidoId"]!.ToString() == credito)!["mensaje"]!.ToString().Contains("regularice")
            && (await Llamar("POST", "mensajes/enviados", new { clave = "COBRO_VENCIDO", referencia = credito }, comprador)).Estado == 403
            && await Codigo("POST", "mensajes/enviados", new { clave = "NO_EXISTE", referencia = credito }, ventas) == "PLANTILLA_INVALIDA",
            "Enviado el recordatorio, sale de «Por avisar» (un doble clic no lo registra dos veces); la plantilla vuelve a su texto de fábrica");

        // Pedido listo para recoger: aparece hasta que se avisa o se quita de la lista.
        var repartidor = Id(await Ok("POST", "usuarios", new { nombre = "Repartidor S6 mensajes", login = "s6.mensajes", correo = "s6.mensajes@prueba.local", telefono = "70000063",
            clave = "Prueba-S6-2026!", roles = new[] { Id((await Ok("GET", "roles")).AsArray().Single(x => x!["nombre"]!.ToString() == "ENTREGA")!) } }));
        var listo = Id(await Pedido(cliente, [(tocino, 1, "kg", 400)]));
        var entrega = Id(await Ok("POST", "entregas", new { pedidoId = listo, responsableId = repartidor, rutaId = (string?)null, modalidad = "RETIRO_LOCAL", fechaPrevista = DateTime.UtcNow.AddDays(1) }));
        var aviso = Pendiente((await Ok("GET", "mensajes/pendientes", sesion: ventas)).AsArray(), "PEDIDO_ESTADO", entrega + ":PREPARADA");
        await Ok("POST", "mensajes/enviados", new { clave = "PEDIDO_ESTADO", referencia = entrega + ":PREPARADA", clienteId = cliente, omitido = true }, ventas);
        Check(aviso is not null && aviso["tipo"]!.ToString() == "Pedido listo para recoger" && aviso["mensaje"]!.ToString().Contains("puedes pasar a recogerlo")
            && aviso["mensaje"]!.ToString().Contains("/Seguimiento/") && aviso["ir"]!.ToString() == "/Pedidos/Detalle/" + listo
            && Pendiente((await Ok("GET", "mensajes/pendientes", sesion: ventas)).AsArray(), "PEDIDO_ESTADO", entrega + ":PREPARADA") is null,
            "Un pedido listo para recoger aparece en «Por avisar» con su enlace de seguimiento; quitado de la lista, ya no aparece");

        // Volvió lo que esperaba: avisar por WhatsApp desde «Por avisar» marca el aviso.
        var panceta = await Producto("Panceta S6 avísame", "kg", 52);
        var espera = Id(await Ok("POST", "avisos-disponibilidad", new { productoId = panceta }, comprador));
        await Stock(panceta, 4, "kg", 9);
        var volvio = Pendiente((await Ok("GET", "mensajes/pendientes", sesion: ventas)).AsArray(), "PRODUCTO_VOLVIO", espera);
        await Ok("POST", "mensajes/enviados", new { clave = "PRODUCTO_VOLVIO", referencia = espera }, ventas);
        Check(volvio is not null && volvio["mensaje"]!.ToString().Contains("Panceta S6 avísame") && volvio["mensaje"]!.ToString().Contains("/p/" + panceta)
            && (await Ok("GET", "avisos-disponibilidad/mios", sesion: comprador)).AsArray().Single(x => x!["id"]!.ToString() == espera)!["avisadoEn"] is not null
            && Pendiente((await Ok("GET", "mensajes/pendientes", sesion: ventas)).AsArray(), "PRODUCTO_VOLVIO", espera) is null,
            "«Volvió lo que esperaba» sale en «Por avisar» con el enlace del producto; al enviarlo, el aviso queda marcado y el comprador lo ve");

        // Cómo va tu negocio.
        var negocio = await Ok("GET", "negocio", sesion: ventas);
        var meses = negocio["meses"]!.AsArray();
        var vendidos = negocio["masVendidos"]!.AsArray().FirstOrDefault(x => x!["productoId"]!.ToString() == tocino);
        Check(meses.Count == 12 && meses[11]!["mes"]!.ToString() == DateTime.UtcNow.AddHours(-4).ToString("yyyy-MM")
            && Dec(negocio["resumen"]!["vendido"]) - vendidoAntes == 1200 && negocio["resumen"]!["enCurso"]!.GetValue<bool>()
            && vendidos is not null && Dec(vendidos["importe"]) == 1200 && Dec(vendidos["cantidad"]) == 3 && vendidos["pedidos"]!.GetValue<int>() == 2
            && negocio["mejoresClientes"]!.AsArray().Any(x => x!["clienteId"]!.ToString() == cliente && Dec(x["importe"]) == 1200)
            && negocio["resumen"]!["texto"]!.ToString().StartsWith("Resumen de ") && Dec(negocio["porCobrar"]) >= 800 && negocio["resumen"]!["texto"]!.ToString().Contains("Tocino S6 mensajes (Bs 1.200,00)"),
            "«Cómo va tu negocio»: 12 meses hasta el actual; lo vendido sube con cada pedido; el tocino figura entre lo más vendido (3 kg, Bs 1.200, 2 pedidos), también en el resumen para WhatsApp, y su cliente entre los mejores");
        var quieto = await Producto("Manteca S6 quieta", "kg", 15);
        var loteViejo = "S6V" + Random.Shared.Next(1000, 9999);
        var lote = Id(await Ok("POST", "lotes/externos", new { productoId = quieto, codigo = loteViejo, referencia = loteViejo, procedencia = "Proveedor de prueba",
            fechaProduccion = DateTime.UtcNow.AddDays(-30), vencimiento = DateTime.UtcNow.AddDays(60) }));
        var pesaje = Id(await Ok("POST", "pesajes", new { loteId = lote, pesoBruto = 8m, tara = 0, unidad = "kg", observacion = "Prueba" }));
        await Ok("POST", "entradas-inventario", new { pesajeId = pesaje, camaraId = camara });
        var sinMovimiento = (await Ok("GET", "negocio?dias=90", sesion: ventas))["sinMovimiento"]!.AsArray();
        Check(sinMovimiento.Any(x => x!["productoId"]!.ToString() == quieto && x["ultimaVenta"] is null && Dec(x["stock"]) == 8)
            && !sinMovimiento.Any(x => x!["productoId"]!.ToString() == tocino || x!["productoId"]!.ToString() == panceta)
            && await Codigo("GET", "negocio?mes=2020-01", sesion: ventas) == "MES_INVALIDO" && await Codigo("GET", "negocio?dias=3", sesion: ventas) == "DIAS_INVALIDOS"
            && (await Llamar("GET", "negocio", sesion: almacen)).Estado == 403 && (await Llamar("GET", "negocio", sesion: comprador)).Estado == 403,
            "Lo que tiene stock hace un mes sin venderse aparece «sin movimiento»; lo vendido o recién llegado no. Solo lo ve quien maneja dinero");
    }

    /// <summary>«Mi cuenta»: sesiones, contraseña, ofertas, cancelar una solicitud y eliminar la cuenta del comprador.</summary>
    private static async Task CuentaDelComprador(string ventas, string compradorTienda)
    {
        const string windows = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36";
        const string iphone = "Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Mobile/15E148 Safari/604.1";
        var sufijo = Random.Shared.Next(10000, 99999).ToString();
        var login = "cuenta.s6." + sufijo;
        var nombre = "Comprador S6 cuenta " + sufijo;
        var telefono = "7" + Random.Shared.Next(1000000, 9999999);
        await Ok("POST", "auth/registro-comprador", new { nombre, login, correo = login + "@prueba.local", clave = "Cuenta-S6-2026!", telefono, recibirOfertas = true });
        string Token(JsonNode n) => n["token"]!.ToString();
        var compu = Token(await Ok("POST", "auth/login", new { login, clave = "Cuenta-S6-2026!", dispositivo = windows }));
        var celular = Token(await Ok("POST", "auth/login", new { login, clave = "Cuenta-S6-2026!", dispositivo = iphone }));
        var cuenta = await Ok("GET", "mi-cuenta", sesion: compu);
        var sesiones = cuenta["sesiones"]!.AsArray();
        var cerradas = await Ok("POST", "mi-cuenta/cerrar-sesiones", sesion: compu);
        Check(sesiones.Count == 2 && sesiones.Single(x => x!["actual"]!.GetValue<bool>())!["dispositivo"]!.ToString() == "Chrome en Windows"
            && sesiones.Any(x => x!["dispositivo"]!.ToString() == "Safari en iPhone") && cuenta["comprador"]!.GetValue<bool>()
            && cerradas["cerradas"]!.GetValue<int>() == 1 && !cerradas["incluyeActual"]!.GetValue<bool>()
            && (await Llamar("GET", "mi-cuenta", sesion: celular)).Estado == 401 && (await Llamar("GET", "mi-cuenta", sesion: compu)).Estado == 200
            && (await Ok("GET", "mi-cuenta", sesion: ventas))["sesiones"]!.AsArray().Count >= 1,
            "«Mi cuenta» muestra las sesiones abiertas con el navegador y el sistema; «cerrar las demás» deja fuera al celular y no a esta");

        var otra = Token(await Ok("POST", "auth/login", new { login, clave = "Cuenta-S6-2026!" }));
        var mala = await Codigo("PUT", "mi-cuenta/clave", new { actual = "No-es-la-clave", nueva = "Nueva-S6-2026!" }, compu);
        var igual = await Codigo("PUT", "mi-cuenta/clave", new { actual = "Cuenta-S6-2026!", nueva = "Cuenta-S6-2026!" }, compu);
        var cambio = await Ok("PUT", "mi-cuenta/clave", new { actual = "Cuenta-S6-2026!", nueva = "Nueva-S6-2026!" }, compu);
        Check(mala == "CLAVE_INCORRECTA" && igual == "CLAVE_IGUAL" && cambio["cerradas"]!.GetValue<int>() == 1
            && (await Llamar("GET", "mi-cuenta", sesion: otra)).Estado == 401 && (await Llamar("GET", "mi-cuenta", sesion: compu)).Estado == 200
            && await Codigo("POST", "auth/login", new { login, clave = "Cuenta-S6-2026!" }) == "CREDENCIALES_INVALIDAS"
            && (await Llamar("POST", "auth/login", new { login, clave = "Nueva-S6-2026!" })).Estado == 200,
            "Cambiar la contraseña pide la actual y una distinta; cierra las demás sesiones y la anterior ya no sirve");

        // Quiero recibir ofertas: sale en «Por avisar» con cada oferta vigente; si se arrepiente, deja de salir.
        var cliente = Id((await Ok("GET", $"clientes?busqueda={Uri.EscapeDataString(nombre)}", sesion: ventas))["elementos"]!.AsArray().Single()!);
        var jamon = await Producto("Jamón S6 en oferta", "kg", 70);
        var promo = Id(await Ok("POST", "promociones", new { tipo = "OFERTA", nombre = "Oferta jamón S6", productoId = jamon, porcentaje = 15m, desde = DateTime.UtcNow.AddMinutes(-5), hasta = DateTime.UtcNow.AddDays(3) }));
        var referencia = $"{Guid.Parse(promo):N}:{Guid.Parse(cliente):N}";
        async Task<JsonNode?> OfertaPendiente() => (await Ok("GET", "mensajes/pendientes", sesion: ventas)).AsArray()
            .FirstOrDefault(x => x!["clave"]!.ToString() == "OFERTA_NUEVA" && x["referencia"]!.ToString() == referencia);
        var ficha = await Ok("GET", $"clientes/{cliente}", sesion: ventas);
        var pendiente = await OfertaPendiente();
        var sinOfertas = await Ok("PUT", "mi-cuenta/preferencias", new { recibeOfertas = false }, compu);
        var yaNo = await OfertaPendiente();
        await Ok("PUT", "mi-cuenta/preferencias", new { recibeOfertas = true }, compu);
        Check(ficha["recibeOfertas"]!.GetValue<bool>() && ficha["recibeOfertasDesde"] is not null
            && pendiente is not null && pendiente["mensaje"]!.ToString().Contains("Jamón S6 en oferta con 15 % de descuento") && pendiente["mensaje"]!.ToString().Contains("/p/" + jamon)
            && pendiente["enlaceWhatsApp"]!.ToString().StartsWith("https://wa.me/591" + telefono)
            && !sinOfertas["recibeOfertas"]!.GetValue<bool>() && sinOfertas["recibeOfertasDesde"] is null && yaNo is null
            && await Codigo("PUT", "mi-cuenta/preferencias", new { recibeOfertas = true }, ventas) == "COMPRADOR_REQUERIDO",
            "«Quiero recibir ofertas»: el cliente que aceptó aparece en «Por avisar» con la oferta y su enlace; si desmarca la casilla, deja de aparecer");

        // Cancelar lo que todavía no es pedido.
        var solicitud = Id(await Ok("POST", "cotizaciones/solicitudes", new { detalles = new[] { new { productoId = jamon, cantidad = 3m } } }, compu));
        var porVentas = await Llamar("POST", $"cotizaciones/{solicitud}/cancelar-solicitud", new { motivo = "Prueba" }, ventas);
        var deOtro = await Llamar("POST", $"cotizaciones/{solicitud}/cancelar-solicitud", new { motivo = "No es mía" }, compradorTienda);
        await Ok("POST", $"cotizaciones/{solicitud}/cancelar-solicitud", new { motivo = "Ya no lo necesito" }, compu);
        var cancelada = await Ok("GET", $"cotizaciones/{solicitud}", sesion: compu);
        var aceptada = Id(await Ok("POST", "cotizaciones", new { clienteId = cliente, canal = "PORTAL", vigenteHasta = DateTime.UtcNow.AddDays(2),
            detalles = new[] { new { productoId = jamon, cantidad = 2m, unidad = "kg", precioUnitario = 70m } } }));
        await Ok("POST", $"cotizaciones/{aceptada}/presentar");
        await Ok("POST", $"cotizaciones/{aceptada}/aceptar", sesion: compu);
        await Ok("POST", $"cotizaciones/{aceptada}/cancelar-solicitud", sesion: compu);
        var confirmar = await Codigo("POST", "pedidos", new { cotizacionId = aceptada, fechaComprometida = DateTime.UtcNow.AddDays(1), condicionPago = "CONTADO" });
        var version = await Codigo("POST", $"cotizaciones/{aceptada}/nueva-version", new { vigenteHasta = DateTime.UtcNow.AddDays(3) });
        await Stock(jamon, 10, "kg", 9);
        var conPedido = Id(await Ok("POST", "cotizaciones", new { clienteId = cliente, canal = "PORTAL", vigenteHasta = DateTime.UtcNow.AddDays(2),
            detalles = new[] { new { productoId = jamon, cantidad = 1m, unidad = "kg", precioUnitario = 70m } } }));
        await Ok("POST", $"cotizaciones/{conPedido}/presentar");
        await Ok("POST", $"cotizaciones/{conPedido}/aceptar", sesion: compu);
        await Ok("POST", "pedidos", new { cotizacionId = conPedido, fechaComprometida = DateTime.UtcNow.AddDays(1), condicionPago = "CONTADO" });
        Check(porVentas.Estado == 403 && deOtro.Estado is 403 or 404 && cancelada["estado"]!.ToString() == "CANCELADA"
            && cancelada["motivoRespuesta"]!.ToString() == "Cancelada por el cliente: Ya no lo necesito"
            && await Codigo("POST", $"cotizaciones/{solicitud}/cancelar-solicitud", null, compu) == "TRANSICION_INVALIDA"
            && confirmar == "COTIZACION_NO_ACEPTADA" && version == "VERSION_NO_PERMITIDA"
            && await Codigo("POST", $"cotizaciones/{conPedido}/cancelar-solicitud", null, compu) == "COTIZACION_YA_TIENE_PEDIDO",
            "El comprador cancela su solicitud o la cotización aceptada mientras no sea pedido; cancelada ya no se confirma. Un pedido se cancela con la chanchería");

        // Eliminar la cuenta: sin historial se borran también sus datos; con historial se conserva la ficha de venta.
        var nuevoLogin = "borrar.s6." + sufijo;
        await Ok("POST", "auth/registro-comprador", new { nombre = "Comprador S6 borrar " + sufijo, login = nuevoLogin, correo = nuevoLogin + "@prueba.local", clave = "Borrar-S6-2026!", telefono = "7" + Random.Shared.Next(1000000, 9999999), recibirOfertas = true });
        var sinHistorial = Token(await Ok("POST", "auth/login", new { login = nuevoLogin, clave = "Borrar-S6-2026!" }));
        var claveMala = await Codigo("POST", "mi-cuenta/eliminar", new { clave = "Otra-clave-2026" }, sinHistorial);
        var fichaBorrada = Id((await Ok("GET", $"clientes?busqueda={Uri.EscapeDataString("Comprador S6 borrar " + sufijo)}", sesion: ventas))["elementos"]!.AsArray().Single()!);
        var usuarioBorrado = Id((await Ok("GET", $"usuarios?busqueda={nuevoLogin}"))["elementos"]!.AsArray().Single()!);
        var borrada = await Ok("POST", "mi-cuenta/eliminar", new { clave = "Borrar-S6-2026!", motivo = "Prueba" }, sinHistorial);
        Check(claveMala == "CLAVE_INCORRECTA" && !borrada["clienteConservado"]!.GetValue<bool>()
            && (await Llamar("GET", "mi-cuenta", sesion: sinHistorial)).Estado == 401
            && await Codigo("POST", "auth/login", new { login = nuevoLogin, clave = "Borrar-S6-2026!" }) == "CREDENCIALES_INVALIDAS"
            && (await Ok("GET", $"clientes?busqueda={Uri.EscapeDataString("Comprador S6 borrar " + sufijo)}", sesion: ventas))["elementos"]!.AsArray().Count == 0
            && (await Llamar("POST", "auth/registro-comprador", new { nombre = "Comprador S6 vuelve", login = nuevoLogin, correo = nuevoLogin + "@prueba.local", clave = "Vuelve-S6-2026!", telefono = (string?)null })).Estado == 201
            && await Codigo("POST", "mi-cuenta/eliminar", new { clave = "Prueba-S6-2026!" }, ventas) == "CUENTA_DEL_PERSONAL",
            "Eliminar la cuenta pide la contraseña; sin compras se borran la cuenta y la ficha, el usuario y el correo quedan libres. El personal no se elimina solo");

        var papelera = (await Ok("GET", "papelera?tamanoPagina=100&busqueda=titular"))["elementos"]!.AsArray()
            .Concat((await Ok("GET", "papelera?tipo=Cliente&tamanoPagina=100"))["elementos"]!.AsArray()).ToList();
        var filaUsuario = papelera.Single(x => x!["id"]!.ToString() == usuarioBorrado)!;
        var filaCliente = papelera.First(x => x!["id"]!.ToString() == fichaBorrada)!;
        Check(filaUsuario["codigo"]!.ToString() == "" && filaUsuario["descripcion"]!.ToString() == "Cuenta eliminada por su titular"
            && !filaUsuario["restaurable"]!.GetValue<bool>() && !filaCliente["restaurable"]!.GetValue<bool>()
            && await Codigo("POST", $"papelera/Usuario/{usuarioBorrado}/restaurar?motivo=Prueba%20de%20restaurar") == "DATOS_BORRADOS"
            && await Codigo("POST", $"papelera/Cliente/{fichaBorrada}/restaurar?motivo=Prueba%20de%20restaurar") == "DATOS_BORRADOS",
            "En la papelera, la cuenta que borró su titular no muestra un código técnico y no se restaura (sus datos ya no existen), tampoco su ficha");

        var abierta = Id(await Ok("POST", "cotizaciones/solicitudes", new { detalles = new[] { new { productoId = jamon, cantidad = 1m } } }, compu));
        var conHistorial = await Ok("POST", "mi-cuenta/eliminar", new { clave = "Nueva-S6-2026!" }, compu);
        var fichaDespues = await Ok("GET", $"clientes/{cliente}", sesion: ventas);
        Check(conHistorial["clienteConservado"]!.GetValue<bool>() && conHistorial["solicitudesCanceladas"]!.GetValue<int>() == 1
            && (await Ok("GET", $"cotizaciones/{abierta}"))["estado"]!.ToString() == "CANCELADA" && (await Ok("GET", $"cotizaciones/{conPedido}"))["estado"]!.ToString() == "ACEPTADA"
            && fichaDespues["nombre"]!.ToString() == nombre && !fichaDespues["recibeOfertas"]!.GetValue<bool>() && fichaDespues["cuentaPortal"] is null
            && (await Ok("GET", "mensajes/pendientes", sesion: ventas)).AsArray().All(x => x!["clienteId"]?.ToString() != cliente || x["clave"]!.ToString() != "OFERTA_NUEVA"),
            "Con compras, la ficha y sus pedidos se conservan como registros de venta: se cancela lo que no era pedido y deja de recibir ofertas");
    }

    private static async Task TrazabilidadYQr()
    {
        var telefono = "6" + Random.Shared.Next(1000000, 9999999);
        var cliente = Id(await Ok("POST", "clientes", new { nombre = "Cliente S6 trazabilidad", tipo = "Restaurante", telefono, direccion = "Calle de prueba",
            identificacionFiscal = "", tipoDocumento = "SIN_ESPECIFICAR", condicionHabitual = "CONTADO", observaciones = "" }));
        var chorizo = await Producto("Chorizo trazable S6", "kg", 40);
        var (lote, _) = await Stock(chorizo, 6, "kg", 9);
        var codigoLote = (await Ok("GET", $"lotes?id={lote}"))["elementos"]!.AsArray().Single()!["codigo"]!.ToString();
        var venta = await Ok("POST", "ventas-rapidas", new { clienteId = cliente, lineas = new[] { new { productoId = chorizo, cantidad = 2m } },
            modalidad = "CONTADO", pago = new { importe = 0m, medio = "Efectivo", todo = true }, seLlevaAhora = true });
        var pedido = await Ok("GET", $"pedidos/{venta["pedidoId"]}");
        var pedidoCodigo = pedido["codigo"]!.ToString();

        // QR del producto: la página pública.
        var (estado, publico) = await Llamar("GET", $"catalogo-publico/{chorizo}");
        var textoPublico = publico!.ToJsonString();
        Check(estado == 200 && publico["nombre"]!.ToString() == "Chorizo trazable S6" && Dec(publico["precio"]) == 40 && publico["disponible"]!.GetValue<bool>()
            && !textoPublico.Contains("costo", StringComparison.OrdinalIgnoreCase) && !textoPublico.Contains("fisico", StringComparison.OrdinalIgnoreCase)
            && !textoPublico.Contains("reserv", StringComparison.OrdinalIgnoreCase),
            "El QR del producto abre su página sin iniciar sesión: nombre, precio de venta y si hay hoy, sin costos ni existencias exactas");
        var agotado = await Producto("Morcilla sin stock S6", "kg", 30);
        var sinStock = (await Ok("GET", $"catalogo-publico/{agotado}"))["disponible"]!.GetValue<bool>();
        await Ok("POST", $"productos/{agotado}/estado", new { activo = false });
        Check(!sinStock && (await Llamar("GET", $"catalogo-publico/{agotado}")).Estado == 404 && (await Llamar("GET", $"catalogo-publico/{Guid.NewGuid()}")).Estado == 404,
            "Sin stock la página pública dice que es a pedido; un producto desactivado o inexistente no se muestra");

        // Trazabilidad del lote: hacia atrás y hacia adelante.
        var traza = await Ok("GET", $"trazabilidad/lotes/{codigoLote.ToLowerInvariant()}");
        var reserva = traza["reservas"]!.AsArray().Single()!;
        Check(traza["id"]!.ToString() == lote && traza["producto"]!["id"]!.ToString() == chorizo && traza["orden"] is null
            && traza["procedencia"]!.ToString() == "Proveedor de prueba" && traza["pesajes"]!.AsArray().Count == 1 && traza["existencias"]!.AsArray().Count == 1
            && Dec(traza["fisico"]) == 4,
            "La trazabilidad del lote se busca por su código y dice de qué producto es, de dónde vino, su pesaje y en qué cámara está");
        Check(reserva["pedido"]!.ToString() == pedidoCodigo && reserva["estado"]!.ToString() == "CONSUMIDA" && reserva["clienteId"]!.ToString() == cliente
            && reserva["entrega"]!.ToString() == "ENTREGADA" && reserva["notaVenta"]?.ToString().StartsWith("NV-") == true,
            "Hacia adelante: a qué pedido y cliente fue el lote, si se entregó y con qué nota de venta");
        var lotesPedido = (await Ok("GET", $"trazabilidad/pedidos/{venta["pedidoId"]}/lotes")).AsArray();
        Check(lotesPedido.Count == 1 && lotesPedido[0]!["loteId"]!.ToString() == lote && lotesPedido[0]!["lote"]!.ToString() == codigoLote
            && lotesPedido[0]!["estado"]!.ToString() == "CONSUMIDA" && Dec(lotesPedido[0]!["cantidad"]) == 2,
            "Desde el pedido se sabe de qué lote salió cada línea, para llegar a su trazabilidad");
        var almacen = await Sesion("ALMACEN", "s6.almacen.traza");
        var ventas = await Sesion("VENTAS", "s6.ventas.traza");
        var vistaAlmacen = (await Ok("GET", $"trazabilidad/lotes/{lote}", sesion: almacen))["reservas"]!.AsArray().Single()!;
        Check(vistaAlmacen["pedido"]!.ToString() == pedidoCodigo && vistaAlmacen["cliente"] is null && vistaAlmacen["notaVenta"] is null
            && (await Llamar("GET", $"trazabilidad/lotes/{lote}", sesion: ventas)).Estado == 403
            && (await Llamar("GET", "trazabilidad/lotes/NO-EXISTE-S6")).Estado == 404,
            "Almacén ve a qué pedido fue el lote pero no el cliente ni la nota; quien no consulta inventario no abre la trazabilidad");

        // Lo que cada perfil ve de un producto.
        var deAdmin = await Ok("GET", $"trazabilidad/productos/{chorizo}");
        var deVentas = await Ok("GET", $"trazabilidad/productos/{chorizo}", sesion: ventas);
        var deAlmacen = await Ok("GET", $"trazabilidad/productos/{chorizo}", sesion: almacen);
        Check(deAdmin["lotes"]!.AsArray().Any(x => x!["codigo"]!.ToString() == codigoLote) && Dec(deAdmin["disponible"]) == 4
            && deAdmin["pedidos"]!.AsArray().Any(x => x!["pedido"]!.ToString() == pedidoCodigo)
            && deVentas["lotes"] is null && deVentas["disponible"] is null && deVentas["pedidos"]!.AsArray().Count > 0
            && deAlmacen["lotes"]!.AsArray().Count > 0 && deAlmacen["pedidos"] is null,
            "En la ficha del producto cada perfil ve su parte: lotes y stock con inventario, pedidos recientes con pedidos");

        // Buscador.
        var porLote = (await Ok("GET", $"buscar?q={codigoLote}")).AsArray();
        var porPedido = (await Ok("GET", $"buscar?q={pedidoCodigo}")).AsArray();
        var porSeguimiento = (await Ok("GET", $"buscar?q={pedido["codigoSeguimiento"]}")).AsArray();
        Check(porLote[0]!["tipo"]!.ToString() == "LOTE" && porLote[0]!["id"]!.ToString() == lote
            && porPedido[0]!["tipo"]!.ToString() == "PEDIDO" && porPedido[0]!["codigo"]!.ToString() == pedidoCodigo
            && porSeguimiento.Any(x => x!["id"]!.ToString() == venta["pedidoId"]!.ToString())
            && (await Ok("GET", "buscar?q=P")).AsArray().Count == 0,
            "El buscador encuentra un lote, un pedido o el código de seguimiento, con lo exacto primero; menos de 2 letras no busca");
        Check(!(await Ok("GET", $"buscar?q={codigoLote}", sesion: ventas)).AsArray().Any(x => x!["tipo"]!.ToString() == "LOTE")
            && !(await Ok("GET", $"buscar?q={pedidoCodigo}", sesion: almacen)).AsArray().Any(x => x!["tipo"]!.ToString() == "PEDIDO"),
            "El buscador solo devuelve lo que el perfil puede consultar");
        var codigoPortal = (await Ok("POST", $"clientes/{cliente}/invitacion-portal"))["codigo"]!.ToString();
        await Ok("POST", "auth/activar-cliente", new { telefono, codigo = codigoPortal, login = "traza.s6", correo = "traza.s6@prueba.local", clave = "Traza-S6-2026!" });
        var comprador = (await Ok("POST", "auth/login", new { login = "traza.s6", clave = "Traza-S6-2026!" }))["token"]!.ToString();
        var suyos = (await Ok("GET", $"buscar?q={pedidoCodigo}", sesion: comprador)).AsArray();
        Check(suyos.Count == 1 && suyos[0]!["tipo"]!.ToString() == "PEDIDO" && (await Ok("GET", "buscar?q=PED-", sesion: comprador)).AsArray().All(x => x!["tipo"]!.ToString() != "PEDIDO" || x["titulo"]!.ToString().Contains("Cliente S6 trazabilidad"))
            && (await Ok("GET", $"buscar?q={codigoLote}", sesion: comprador)).AsArray().Count == 0
            && (await Llamar("GET", $"trazabilidad/productos/{chorizo}", sesion: comprador)).Estado == 403,
            "El comprador solo encuentra sus propios pedidos y documentos; no ve lotes ni la trazabilidad interna");
    }
}
