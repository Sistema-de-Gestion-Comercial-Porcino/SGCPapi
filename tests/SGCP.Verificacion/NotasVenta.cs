using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using SGCP.Api.Comun;

/// <summary>
/// Sprint 5 · Documentos comerciales sin valor fiscal (nota de venta, recibo y estado de cuenta).
/// Los casos de importe en letras no necesitan la API levantada: son los doce de la tabla 3 del enunciado.
/// </summary>
public static class NotasVenta
{
    private static int total;

    private static void Check(bool cumple, string nombre)
    {
        if (!cumple)
            throw new Exception("FALLÓ Notas de venta: " + nombre);
        Console.WriteLine("OK NV " + ++total + " · " + nombre);
    }

    public static async Task Ejecutar(HttpClient http)
    {
        ImporteEnLetrasCasos();

        var autorizacionOriginal = http.DefaultRequestHeaders.Authorization;
        try
        {
            using var login = await http.PostAsJsonAsync("auth/login", new { login = "admin", clave = "Prueba-local-2026!" });
            var acceso = await login.Content.ReadFromJsonAsync<JsonObject>();
            Check(login.IsSuccessStatusCode && acceso?["token"] is not null, "Se obtiene sesión autorizada para probar notas de venta");
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", acceso!["token"]!.GetValue<string>());

            // Integración HTTP: el listado requiere sesión, respeta paginación y valida rangos de fechas.
            using (var listado = await http.GetAsync("notas-venta?pagina=1&tamanoPagina=10"))
            {
                var json = await listado.Content.ReadAsStringAsync();
                Check(listado.IsSuccessStatusCode, $"El listado de notas de venta responde correctamente con sesión autorizada (HTTP {(int)listado.StatusCode}: {json})");
                Check(json.Contains("elementos", StringComparison.OrdinalIgnoreCase), "El listado devuelve la estructura paginada");
            }

            using (var rango = await http.GetAsync("notas-venta?desde=2026-12-20&hasta=2026-12-01"))
            {
                Check((int)rango.StatusCode == 400, "El listado rechaza un rango de fechas invertido");
            }

            using (var pagina = await http.GetAsync("notas-venta?pagina=1&tamanoPagina=10"))
            {
                Check(pagina.IsSuccessStatusCode, "El listado admite el tamaño mínimo permitido");
            }

            await Documentos(http, acceso["token"]!.GetValue<string>());
        }
        finally
        {
            http.DefaultRequestHeaders.Authorization = autorizacionOriginal;
        }
    }

    /// <summary>
    /// Recorrido completo con datos propios: un pedido del comprador se entrega, se emite y anula su nota,
    /// se piden los recibos de un pago y de una seña, y se comparan las cifras del estado de cuenta.
    /// </summary>
    private static async Task Documentos(HttpClient http, string tokenAdmin)
    {
        async Task<(int Estado, JsonNode? Json, byte[] Bytes, string Tipo)> Llamar(string metodo, string ruta, object? cuerpo = null, string? token = null)
        {
            for (var intento = 0; ; intento++)
            {
                using var req = new HttpRequestMessage(new HttpMethod(metodo), ruta);
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token ?? tokenAdmin);
                if (ruta.StartsWith("auth/", StringComparison.Ordinal)) req.Headers.Authorization = null;
                if (cuerpo is not null) req.Content = JsonContent.Create(cuerpo);
                using var res = await http.SendAsync(req);
                var bytes = await res.Content.ReadAsByteArrayAsync();
                // El inicio de sesión tiene límite por ventana: esperar en lugar de desactivarlo.
                if ((int)res.StatusCode == 429 && intento < 13) { await Task.Delay(TimeSpan.FromSeconds(5)); continue; }
                var tipo = res.Content.Headers.ContentType?.MediaType ?? "";
                if ((int)res.StatusCode >= 500) throw new Exception($"NV {metodo} {ruta}: {System.Text.Encoding.UTF8.GetString(bytes)}");
                JsonNode? json = tipo.Contains("json") && bytes.Length > 0 ? JsonNode.Parse(bytes) : null;
                return ((int)res.StatusCode, json, bytes, tipo);
            }
        }
        async Task<JsonNode> Ok(string metodo, string ruta, object? cuerpo = null, string? token = null)
        {
            var r = await Llamar(metodo, ruta, cuerpo, token);
            if (r.Estado >= 300) throw new Exception($"NV {metodo} {ruta}: {r.Estado} {r.Json}");
            return r.Json ?? new JsonObject();
        }
        string Id(JsonNode n) => n["id"]!.ToString();
        decimal Dec(JsonNode? n) => n!.GetValue<decimal>();
        bool EsPdf((int Estado, JsonNode? Json, byte[] Bytes, string Tipo) r) =>
            r.Estado == 200 && r.Tipo == "application/pdf" && r.Bytes.AsSpan(0, 5).SequenceEqual("%PDF-"u8);

        // Comprador dueño del pedido y otro comprador ajeno.
        async Task<(string Token, string Cliente)> Comprador(string login)
        {
            await Ok("POST", "auth/registro-comprador", new { nombre = "Comprador " + login, login, correo = login + "@prueba.local", clave = "Comprador-NV-2026!", telefono = "70000003" });
            var sesion = await Ok("POST", "auth/login", new { login, clave = "Comprador-NV-2026!" });
            return (sesion["token"]!.ToString(), sesion["usuario"]!["clienteId"]!.ToString());
        }
        var (tokenComprador, cliente) = await Comprador("nv.comprador");
        var (tokenAjeno, clienteAjeno) = await Comprador("nv.ajeno");

        // Pedido de 10 kg a Bs 20 (cargo de Bs 200), entregado: despachado y aceptado tal cual.
        var clasificacion = Id(await Ok("POST", "clasificaciones", new { codigo = "NVCLS", nombre = "Clasificación notas de venta", familia = "CARNE_FRESCA", descripcion = "Prueba aislada" }));
        var producto = Id(await Ok("POST", "productos", new { codigo = "NVPRD", nombre = "Pierna de cerdo", presentacion = "Prueba", unidadVenta = "kg", descripcion = "", clasificacionProductoId = clasificacion }));
        await Ok("POST", $"productos/{producto}/precios", new { costoReferencia = 10, precioVenta = 20, vigenteDesde = DateTime.UtcNow.AddDays(-3) });
        var cotizacion = Id(await Ok("POST", "cotizaciones", new { clienteId = cliente, canal = "LOCAL", vigenteHasta = DateTime.UtcNow.AddDays(2), detalles = new[] { new { productoId = producto, cantidad = 10, unidad = "kg", precioUnitario = 20 } } }));
        await Ok("POST", $"cotizaciones/{cotizacion}/presentar");
        await Ok("POST", $"cotizaciones/{cotizacion}/aceptar");
        var pedido = Id(await Ok("POST", "pedidos", new { cotizacionId = cotizacion, fechaComprometida = DateTime.UtcNow.AddDays(1), condicionPago = "CONTADO" }));
        var codigoPedido = (await Ok("GET", $"pedidos/{pedido}"))["codigo"]!.ToString();
        var cargo = Id((await Ok("GET", $"cargos?pedidoId={pedido}"))["elementos"]!.AsArray().Single()!);

        var antes = await Llamar("POST", $"pedidos/{pedido}/nota-venta");
        Check(antes.Estado == 409 && antes.Json?["codigo"]?.ToString() == "PEDIDO_NO_ENTREGADO", "Antes de entregar el pedido, la nota se rechaza con PEDIDO_NO_ENTREGADO");

        var lote = Id(await Ok("POST", "lotes/externos", new { productoId = producto, codigo = "NV-LOTE", referencia = "NV-LOTE", procedencia = "Prueba aislada", fechaProduccion = DateTime.UtcNow.AddDays(-1), vencimiento = DateTime.UtcNow.AddDays(3) }));
        var pesaje = Id(await Ok("POST", "pesajes", new { loteId = lote, pesoBruto = 20m, tara = 0, unidad = "kg", observacion = "Prueba aislada" }));
        await Ok("POST", "entradas-inventario", new { pesajeId = pesaje, camaraId = await CamarasDePrueba.Id(http, "Cámara de verificación notas de venta") });
        var existencia = (await Ok("GET", $"existencias?productoId={producto}"))["elementos"]!.AsArray().Single(x => x!["loteId"]!.ToString() == lote)!["id"]!.ToString();
        var detalle = (await Ok("GET", $"pedidos/{pedido}"))["detalles"]!.AsArray().Single()!["id"]!.ToString();
        await Ok("POST", "reservas", new { detallePedidoId = detalle, existenciaId = existencia, cantidad = 10 });
        var transporte = Id(await Ok("POST", "transportes", new { codigo = "NV-TRANSP", modalidad = "PROPIO", transportista = "Transporte NV", contacto = "70000000", placa = "PRUEBA", descripcionVehiculo = "Datos sintéticos", conservacion = "Condiciones de prueba" }));
        var rolEntrega = Id((await Ok("GET", "roles")).AsArray().Single(x => x!["nombre"]!.ToString() == "ENTREGA")!);
        var repartidor = Id(await Ok("POST", "usuarios", new { nombre = "Repartidor NV", login = "nv.entrega", correo = "nv.entrega@prueba.local", telefono = "70000000", clave = "Prueba-NV-2026!", roles = new[] { rolEntrega } }));
        var ruta = Id(await Ok("POST", "rutas", new { transporteId = transporte, responsableId = repartidor, fecha = DateTime.UtcNow, zona = "Prueba aislada" }));
        var entrega = Id(await Ok("POST", "entregas", new { pedidoId = pedido, rutaId = ruta, responsableId = repartidor, modalidad = "DOMICILIO", fechaPrevista = DateTime.UtcNow }));
        await Ok("POST", $"pedidos/{pedido}/condiciones-pago", new { modalidad = "CREDITO_ACORDADO", importeAutorizado = 200, vencimiento = DateTime.UtcNow.AddDays(5) });
        await Ok("POST", $"entregas/{entrega}/despachar");
        var version = (await Ok("GET", $"pedidos/{pedido}"))["versionEntrega"]!.GetValue<int>();
        await Ok("POST", $"entregas/{entrega}/resolucion", new { tipo = "ACEPTAR", importe = (decimal?)null, cargoId = (string?)null, motivo = "Entrega conforme de prueba", versionActual = version });

        // Nota de venta: emitir, numerar, anular y volver a emitir.
        var primera = await Ok("POST", $"pedidos/{pedido}/nota-venta");
        var numero = primera["numero"]!.GetValue<int>();
        Check(Dec(primera["total"]) == 200 && primera["lineas"]!.AsArray().Count == 1 && primera["codigo"]!.ToString() == $"NV-{numero:000000}",
            "Al entregar, la nota se emite con total igual a la suma de los cargos y número NV-000000");
        var repetida = await Llamar("POST", $"pedidos/{pedido}/nota-venta");
        Check(repetida.Estado == 409 && repetida.Json?["codigo"]?.ToString() == "NOTA_YA_EMITIDA", "Una segunda nota para el mismo pedido se rechaza con NOTA_YA_EMITIDA");
        var sinMotivo = await Llamar("POST", $"notas-venta/{Id(primera)}/anular", new { motivo = "" });
        Check(sinMotivo.Estado == 400 && sinMotivo.Json?["codigo"]?.ToString() == "MOTIVO_REQUERIDO", "Anular sin motivo se rechaza con MOTIVO_REQUERIDO");
        await Ok("POST", $"notas-venta/{Id(primera)}/anular", new { motivo = "Error en la nota de prueba" });
        var segunda = await Ok("POST", $"pedidos/{pedido}/nota-venta");
        Check(segunda["numero"]!.GetValue<int>() == numero + 1, "Anulada la primera, la siguiente nota toma el número siguiente");
        var vigentes = (await Ok("GET", $"notas-venta?clienteId={cliente}"))["elementos"]!.AsArray();
        var conAnuladas = (await Ok("GET", $"notas-venta?clienteId={cliente}&incluirAnuladas=true"))["elementos"]!.AsArray();
        Check(vigentes.Count == 1 && Id(vigentes[0]!) == Id(segunda) && conAnuladas.Count == 2, "El listado sin anuladas no muestra la primera; con «incluir anuladas», sí");
        Check(EsPdf(await Llamar("GET", $"notas-venta/{Id(segunda)}/pdf")), "El PDF de la nota responde application/pdf y empieza con %PDF-");

        // Permisos de la nota: el comprador ve la suya, no la ajena; un perfil sin saldos.consultar, tampoco.
        Check((await Llamar("GET", $"notas-venta/{Id(segunda)}", token: tokenComprador)).Estado == 200
            && EsPdf(await Llamar("GET", $"notas-venta/{Id(segunda)}/pdf", token: tokenComprador)), "El comprador ve la nota de su cliente y descarga el PDF");
        Check((await Llamar("GET", $"notas-venta/{Id(segunda)}", token: tokenAjeno)).Estado == 403, "Un comprador recibe 403 con la nota de otro cliente");
        var tokenRepartidor = (await Ok("POST", "auth/login", new { login = "nv.entrega", clave = "Prueba-NV-2026!" }))["token"]!.ToString();
        Check((await Llamar("GET", $"notas-venta/{Id(segunda)}", token: tokenRepartidor)).Estado == 403, "Un perfil sin saldos.consultar recibe 403 con la nota");
        Check((await Llamar("POST", $"notas-venta/{Id(segunda)}/anular", new { motivo = "No puede" }, tokenComprador)).Estado == 403, "El comprador no puede anular la nota");

        // Recibos: pago de Bs 100 aplicado al cargo y seña de Bs 50 sin aplicar.
        var pago = Id(await Ok("POST", "pagos", new { clienteId = cliente, referenciaUnica = "NV-PAGO-100", importe = 100, fecha = DateTime.UtcNow, medio = "Efectivo", aplicaciones = new[] { new { cargoId = cargo, importe = 100 } } }));
        var sena = Id(await Ok("POST", "senas", new { pedidoId = pedido, referenciaUnica = "NV-SENA-50", importe = 50, fecha = DateTime.UtcNow, medio = "QR" }));
        var pagoSena = (await Ok("GET", $"pagos?clienteId={cliente}"))["elementos"]!.AsArray().Single(x => x!["referenciaUnica"]!.ToString() == "NV-SENA-50")!["id"]!.ToString();
        var saldoCobranza = Dec((await Ok("GET", $"saldos?clienteId={cliente}"))["total"]);

        var recibo = await Ok("GET", $"pagos/{pago}/recibo");
        Check(recibo["importeEnLetras"]!.ToString() == "CIEN 00/100 BOLIVIANOS" && recibo["tipo"]!.ToString() == "PAGO"
            && recibo["aplicaciones"]!.AsArray().Single()!["pedido"]!.ToString() == codigoPedido && Dec(recibo["aplicaciones"]![0]!["importe"]) == 100,
            "Recibo de un pago de Bs 100: «CIEN 00/100 BOLIVIANOS» y el pedido al que se aplicó");
        Check(Dec(recibo["saldoActualCliente"]) == saldoCobranza && saldoCobranza == 100,
            "El saldo actual del recibo es solo el del cliente (igual a saldos?clienteId=), sin los cargos de otros clientes");
        var reciboSena = await Ok("GET", $"pagos/{pagoSena}/recibo");
        Check(reciboSena["tipo"]!.ToString() == "SENA" && reciboSena["pedidoCodigo"]!.ToString() == codigoPedido, "Una seña de Bs 50 sale marcada SENA, con el código del pedido (PED-…), no su identificador");
        Check(EsPdf(await Llamar("GET", $"pagos/{pagoSena}/recibo/pdf")), "El PDF del recibo responde application/pdf y empieza con %PDF-");
        Check((await Llamar("GET", $"pagos/{pago}/recibo", token: tokenComprador)).Estado == 200
            && (await Llamar("GET", $"pagos/{pago}/recibo", token: tokenAjeno)).Estado == 403, "El comprador ve su recibo; un comprador ajeno recibe 403");

        // Estado de cuenta: cargo 200, pago 100 y seña 50 sin aplicar dan saldo 50.
        var hoy = HoraBolivia.Dia(DateTime.UtcNow);
        var estado = await Ok("GET", $"clientes/{cliente}/estado-cuenta?desde={hoy:yyyy-MM-dd}&hasta={hoy:yyyy-MM-dd}");
        var movimientos = estado["movimientos"]!.AsArray();
        Check(Dec(estado["saldo"]) == 50 && Dec(estado["totalDebe"]) == 200 && Dec(estado["totalHaber"]) == 150,
            "Estado de cuenta: cargo de Bs 200, pago de Bs 100 y seña de Bs 50 dejan saldo de Bs 50");
        Check(Dec(estado["saldo"]) == saldoCobranza - 50, "El saldo final es el de Cobranza menos la seña vigente sin aplicar ni devolver");
        Check(movimientos.Any(x => x!["documento"]!.ToString() == $"{codigoPedido} · {segunda["codigo"]}"), "El cargo del pedido con nota muestra «PED-… · NV-…»");
        Check(movimientos.Any(x => x!["documento"]!.ToString() == "NV-SENA-50" && x["concepto"]!.ToString().StartsWith("Seña")), "La seña se muestra como seña, al haber");
        var pedidoEstado = estado["pedidos"]!.AsArray().Single(x => x!["pedidoId"]!.ToString() == pedido)!;
        Check(pedidoEstado["vencimiento"] is not null && !pedidoEstado["vencido"]!.GetValue<bool>() && pedidoEstado["diasAtraso"]!.GetValue<int>() == 0,
            "El pedido con saldo muestra su vencimiento y 0 días de atraso mientras no vence");
        var despues = await Ok("GET", $"clientes/{cliente}/estado-cuenta?desde={hoy.AddDays(1):yyyy-MM-dd}&hasta={hoy.AddDays(1):yyyy-MM-dd}");
        var primeraLinea = despues["movimientos"]!.AsArray()[0]!;
        Check(primeraLinea["concepto"]!.ToString() == "Saldo anterior" && Dec(primeraLinea["saldo"]) == 50 && Dec(despues["saldo"]) == 50,
            "Con «desde» posterior a los movimientos, la primera línea es «Saldo anterior» y el saldo no cambia");
        var invertido = await Llamar("GET", $"clientes/{cliente}/estado-cuenta?desde={hoy:yyyy-MM-dd}&hasta={hoy.AddDays(-1):yyyy-MM-dd}");
        Check(invertido.Estado == 400 && invertido.Json?["codigo"]?.ToString() == "FILTRO_INVALIDO", "Un rango invertido se rechaza con FILTRO_INVALIDO");

        // Devolución de la seña: vuelve al debe en su fecha.
        await Ok("POST", $"senas/{sena}/resolver", new { motivo = "Se devuelve la seña de prueba", importeDevuelto = 50, fechaDevolucion = DateTime.UtcNow, medioDevolucion = "Efectivo", referenciaDevolucion = "NV-DEV-50" });
        var conDevolucion = await Ok("GET", $"clientes/{cliente}/estado-cuenta?desde={hoy:yyyy-MM-dd}&hasta={hoy:yyyy-MM-dd}");
        Check(Dec(conDevolucion["saldo"]) == 100 && conDevolucion["movimientos"]!.AsArray().Any(x => x!["documento"]!.ToString() == "NV-DEV-50" && Dec(x["debe"]) == 50),
            "La devolución de la seña va al debe y el saldo vuelve a ser el de Cobranza");

        // Recibo anulado y permisos del estado de cuenta.
        await Ok("POST", $"pagos/{pago}/anular", new { motivo = "Pago anulado de prueba" });
        var anulado = await Ok("GET", $"pagos/{pago}/recibo");
        Check(anulado["anulado"]!.GetValue<bool>() && anulado["motivoAnulacion"]!.ToString() == "Pago anulado de prueba", "Un pago anulado sigue teniendo recibo, marcado y con su motivo");
        Check(EsPdf(await Llamar("GET", $"clientes/{cliente}/estado-cuenta/pdf?desde={hoy:yyyy-MM-dd}&hasta={hoy:yyyy-MM-dd}")), "El PDF del estado de cuenta responde application/pdf y empieza con %PDF-");
        Check((await Llamar("GET", $"clientes/{cliente}/estado-cuenta", token: tokenComprador)).Estado == 200
            && (await Llamar("GET", $"clientes/{cliente}/estado-cuenta", token: tokenAjeno)).Estado == 403
            && (await Llamar("GET", $"clientes/{clienteAjeno}/estado-cuenta", token: tokenAjeno)).Estado == 200,
            "El comprador ve el estado de cuenta de su cliente y recibe 403 con el de otro");
        Check((await Llamar("GET", $"clientes/{cliente}/estado-cuenta", token: tokenRepartidor)).Estado == 403, "Un perfil sin saldos.consultar recibe 403 con el estado de cuenta");
    }

    private static void ImporteEnLetrasCasos()
    {
        var casos = new (decimal Importe, string Esperado)[]
        {
            (0.00m, "CERO 00/100 BOLIVIANOS"),
            (1.00m, "UN 00/100 BOLIVIANOS"),
            (21.00m, "VEINTIÚN 00/100 BOLIVIANOS"),
            (100.00m, "CIEN 00/100 BOLIVIANOS"),
            (101.00m, "CIENTO UN 00/100 BOLIVIANOS"),
            (114.00m, "CIENTO CATORCE 00/100 BOLIVIANOS"),
            (215.00m, "DOSCIENTOS QUINCE 00/100 BOLIVIANOS"),
            (1000.00m, "MIL 00/100 BOLIVIANOS"),
            (1500.50m, "MIL QUINIENTOS 50/100 BOLIVIANOS"),
            (21000.00m, "VEINTIÚN MIL 00/100 BOLIVIANOS"),
            (1000000.00m, "UN MILLÓN 00/100 BOLIVIANOS"),
            (2500000.75m, "DOS MILLONES QUINIENTOS MIL 75/100 BOLIVIANOS"),
        };
        foreach (var (importe, esperado) in casos)
            Check(ImporteEnLetras.Bolivianos(importe) == esperado, $"Importe en letras de {importe:0.00}: {esperado}");

        var lanzo = false;
        try { ImporteEnLetras.Bolivianos(-1m); }
        catch (ArgumentOutOfRangeException) { lanzo = true; }
        Check(lanzo, "Un importe negativo lanza ArgumentOutOfRangeException");
    }
}
