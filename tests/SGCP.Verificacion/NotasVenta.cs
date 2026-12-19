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
        PdfNotaVentaLarga();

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
        // Sprint 6: el pedido se confirmó sin stock; la entrada física le reservó solo los 10 kg.
        Check((await Ok("GET", $"pedidos/{pedido}"))["detalles"]!.AsArray().Single()!["reservado"]!.GetValue<decimal>() == 10, "La entrada física reserva sola el pedido que la esperaba");
        var transporte = Id(await Ok("POST", "transportes", new { codigo = "NV-TRANSP", modalidad = "PROPIO", transportista = "Transporte NV", contacto = "70000000", placa = "PRUEBA", descripcionVehiculo = "Datos sintéticos", conservacion = "Condiciones de prueba" }));
        var rolEntrega = Id((await Ok("GET", "roles")).AsArray().Single(x => x!["nombre"]!.ToString() == "ENTREGA")!);
        var repartidor = Id(await Ok("POST", "usuarios", new { nombre = "Repartidor NV", login = "nv.entrega", correo = "nv.entrega@prueba.local", telefono = "70000000", clave = "Prueba-NV-2026!", roles = new[] { rolEntrega } }));
        var ruta = Id(await Ok("POST", "rutas", new { transporteId = transporte, responsableId = repartidor, fecha = DateTime.UtcNow, zona = "Prueba aislada" }));
        var entrega = Id(await Ok("POST", "entregas", new { pedidoId = pedido, rutaId = ruta, responsableId = repartidor, modalidad = "DOMICILIO", fechaPrevista = DateTime.UtcNow }));
        await Ok("POST", $"pedidos/{pedido}/garantias", new { tipo = "CHEQUE", importe = 100000, descripcion = "Cheque de garantía de prueba" });
        await Ok("POST", $"pedidos/{pedido}/condiciones-pago", new { modalidad = "CREDITO_ACORDADO", importeAutorizado = 200, vencimiento = DateTime.UtcNow.AddDays(5) });
        await Ok("POST", $"entregas/{entrega}/despachar");
        var version = (await Ok("GET", $"pedidos/{pedido}"))["versionEntrega"]!.GetValue<int>();
        await Ok("POST", $"entregas/{entrega}/resolucion", new { tipo = "ACEPTAR", importe = (decimal?)null, cargoId = (string?)null, motivo = "Entrega conforme de prueba", versionActual = version });

        // Nota de venta: emitir, numerar, anular y volver a emitir.
        // Sprint 6: la nota sale sola al resolver la entrega; no hace falta emitirla.
        var primera = await Ok("GET", $"pedidos/{pedido}/nota-venta");
        var numero = primera["numero"]!.GetValue<int>();
        Check(Dec(primera["total"]) == 200 && primera["lineas"]!.AsArray().Count == 1 && primera["codigo"]!.ToString() == $"NV-{numero:000000}",
            "Al entregar, la nota se emite sola con total igual a la suma de los cargos y número NV-000000");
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
        var pago = Id(await Ok("POST", "pagos", new { clienteId = cliente, comprobante = "NV-PAGO-100", importe = 100, fecha = DateTime.UtcNow, medio = "Efectivo", aplicaciones = new[] { new { cargoId = cargo, importe = 100 } } }));
        var sena = Id(await Ok("POST", "senas", new { pedidoId = pedido, comprobante = "NV-SENA-50", importe = 50, fecha = DateTime.UtcNow, medio = "QR" }));
        var pagoSena = (await Ok("GET", $"pagos?clienteId={cliente}"))["elementos"]!.AsArray().Single(x => x!["comprobante"]!.ToString() == "NV-SENA-50")!["id"]!.ToString();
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
        Check(movimientos.Any(x => x!["documento"]!.ToString().StartsWith("REC-") && x["concepto"]!.ToString().StartsWith("Seña") && x["concepto"]!.ToString().Contains("NV-SENA-50")),
            "La seña se muestra como seña, al haber, con su número de recibo y su comprobante");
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

        // ── Casos límite del estado de cuenta ──────────────────────────────────────────────────────────
        // Regla del enunciado: saldo final = saldos?clienteId= menos las señas vigentes sin aplicar ni devolver.
        // Cliente sin movimientos: estado vacío, saldo cero y PDF igual.
        var vacio = await Ok("GET", $"clientes/{clienteAjeno}/estado-cuenta");
        Check(vacio["movimientos"]!.AsArray().Count == 0 && Dec(vacio["saldo"]) == 0 && vacio["saldoEnLetras"]!.ToString() == "CERO 00/100 BOLIVIANOS"
            && vacio["pedidos"]!.AsArray().Count == 0 && EsPdf(await Llamar("GET", $"clientes/{clienteAjeno}/estado-cuenta/pdf")),
            "Un cliente sin movimientos tiene estado vacío, saldo cero («CERO 00/100 BOLIVIANOS») y su PDF");
        Check((await Llamar("GET", $"clientes/{Guid.NewGuid()}/estado-cuenta")).Estado == 404, "El estado de cuenta de un cliente que no existe responde 404");
        var fechaMala = await Llamar("GET", $"clientes/{cliente}/estado-cuenta?desde=2026-13-45");
        Check(fechaMala.Estado == 400, "Una fecha imposible en el filtro responde 400, no un error del servidor");
        Check((await Llamar("GET", $"pagos/{Guid.NewGuid()}/recibo")).Estado == 404, "El recibo de un pago que no existe responde 404");

        var (_, casos) = await Comprador("nv.casos");
        async Task<(string Pedido, string Cargo)> PedidoDe200()
        {
            var cot = Id(await Ok("POST", "cotizaciones", new { clienteId = casos, canal = "LOCAL", vigenteHasta = DateTime.UtcNow.AddDays(2), detalles = new[] { new { productoId = producto, cantidad = 10, unidad = "kg", precioUnitario = 20 } } }));
            await Ok("POST", $"cotizaciones/{cot}/presentar");
            await Ok("POST", $"cotizaciones/{cot}/aceptar");
            var ped = Id(await Ok("POST", "pedidos", new { cotizacionId = cot, fechaComprometida = DateTime.UtcNow.AddDays(1), condicionPago = "CONTADO" }));
            return (ped, Id((await Ok("GET", $"cargos?pedidoId={ped}"))["elementos"]!.AsArray().Single()!));
        }
        async Task<string> Sena(string ped, string referencia, decimal importe) =>
            Id(await Ok("POST", "senas", new { pedidoId = ped, comprobante = referencia, importe, fecha = DateTime.UtcNow, medio = "Efectivo" }));
        async Task<decimal> Cuadre(decimal senasPendientes)
        {
            var e = await Ok("GET", $"clientes/{casos}/estado-cuenta");
            var cobranza = Dec((await Ok("GET", $"saldos?clienteId={casos}"))["total"]);
            return Dec(e["saldo"]) - (cobranza - senasPendientes);
        }
        object Resolver(string motivo, decimal? devuelto = null, string? referencia = null) => devuelto is null
            ? new { motivo }
            : new { motivo, importeDevuelto = devuelto, fechaDevolucion = DateTime.UtcNow, medioDevolucion = "Efectivo", referenciaDevolucion = referencia };

        var (p1, c1) = await PedidoDe200();
        var s1 = await Sena(p1, "CASO-SENA-APLICADA", 50);
        Check(await Cuadre(50) == 0, "Seña pendiente: el saldo es el de Cobranza menos la seña");
        await Ok("POST", $"senas/{s1}/aplicar", new { cargoId = c1 });
        Check(await Cuadre(0) == 0, "Seña aplicada a un cargo: el saldo coincide con Cobranza (no se descuenta dos veces)");

        var (p2, _) = await PedidoDe200();
        var s2 = await Sena(p2, "CASO-SENA-PARCIAL", 60);
        await Ok("POST", $"senas/{s2}/resolver", Resolver("Se devuelve una parte y se retiene el resto", 20, "CASO-DEV-20"));
        var parcial = await Ok("GET", $"clientes/{casos}/estado-cuenta");
        Check(await Cuadre(0) == 0 && parcial["movimientos"]!.AsArray().Any(x => x!["documento"]!.ToString() == "CASO-DEV-20" && Dec(x["debe"]) == 20)
            && parcial["movimientos"]!.AsArray().Any(x => x!["documento"]!.ToString().StartsWith("REC-") && x["concepto"]!.ToString().StartsWith("Seña retenida") && Dec(x["debe"]) == 40),
            "Seña devuelta en parte: la devolución y lo retenido van al debe y el saldo coincide con Cobranza");
        var codigoP2 = (await Ok("GET", $"pedidos/{p2}"))["codigo"]!.ToString();
        var lineasParcial = parcial["movimientos"]!.AsArray().Select(x => x!["concepto"]!.ToString()).ToList();
        Check(lineasParcial.FindIndex(x => x.StartsWith("Seña del pedido " + codigoP2))
              < lineasParcial.FindIndex(x => x.StartsWith("Devolución de la seña REC-")),
            "La devolución aparece después de la seña que devuelve, aunque tengan la misma hora");

        var (p3, _) = await PedidoDe200();
        var s3 = await Sena(p3, "CASO-SENA-RETENIDA", 30);
        await Ok("POST", $"senas/{s3}/resolver", Resolver("El cliente desiste y se retiene la seña"));
        await Ok("POST", $"pedidos/{p3}/cancelar", new { motivo = "Cliente desiste" });
        Check(await Cuadre(0) == 0, "Seña retenida y pedido cancelado: el pedido sale de la cuenta y la seña retenida no queda a favor del cliente");

        var (p4, c4) = await PedidoDe200();
        var s4 = await Sena(p4, "CASO-SENA-APLICADA-CANCELADA", 40);
        await Ok("POST", $"senas/{s4}/aplicar", new { cargoId = c4 });
        await Ok("POST", $"senas/{s4}/resolver", Resolver("Se retiene la seña aplicada al cancelar"));
        var cancelar4 = await Llamar("POST", $"pedidos/{p4}/cancelar", new { motivo = "Cancelación con seña aplicada" });
        Check(cancelar4.Estado == 204 && await Cuadre(0) == 0, "Seña aplicada y luego pedido cancelado con acuerdo: el saldo coincide con Cobranza");

        var s5 = await Sena(p1, "CASO-SENA-PAPELERA", 25);
        await Ok("POST", $"senas/{s5}/resolver", Resolver("Se devuelve completa", 25, "CASO-DEV-25"));
        await Ok("DELETE", $"senas/{s5}?motivo=Registro de prueba a la papelera");
        var papelera = await Ok("GET", $"clientes/{casos}/estado-cuenta");
        Check(await Cuadre(0) == 0 && !papelera["movimientos"]!.AsArray().Any(x => x!["documento"]!.ToString() == "CASO-DEV-25" || x["concepto"]!.ToString().Contains("CASO-SENA-PAPELERA")),
            "Una seña en la papelera no aparece en el estado de cuenta");

        // Muchos movimientos: el PDF pasa a una segunda hoja y el saldo sigue cuadrando.
        await Sena((await PedidoDe200()).Pedido, "CASO-SENA-PENDIENTE", 10);
        for (var i = 1; i <= 70; i++)
            await Ok("POST", "pagos", new { clienteId = casos, comprobante = $"CASO-PAGO-{i:00}", importe = 1, fecha = DateTime.UtcNow, medio = "Efectivo", aplicaciones = new[] { new { cargoId = c1, importe = 1 } } });
        await Ok("POST", $"pagos/{(await Ok("GET", $"pagos?clienteId={casos}&tamanoPagina=100"))["elementos"]!.AsArray().First(x => x!["comprobante"]!.ToString() == "CASO-PAGO-70")!["id"]}/anular", new { motivo = "Pago anulado de prueba" });
        var largo = await Ok("GET", $"clientes/{casos}/estado-cuenta");
        Check(await Cuadre(10) == 0 && !largo["movimientos"]!.AsArray().Any(x => x!["concepto"]!.ToString().Contains("CASO-PAGO-70")),
            "Con 70 pagos (uno anulado, que no entra) y una seña pendiente, el saldo es el de Cobranza menos esa seña");
        Check(Dec(largo["totalDebe"]) - Dec(largo["totalHaber"]) == Dec(largo["saldo"])
            && largo["movimientos"]!.AsArray().Zip(largo["movimientos"]!.AsArray().Skip(1)).All(par => Dec(par.Second!["saldo"]) == Dec(par.First!["saldo"]) + Dec(par.Second["debe"]) - Dec(par.Second["haber"])),
            "El saldo corrido de cada línea es el anterior más el debe menos el haber, y los totales cuadran con el saldo");
        var pdfLargo = await Llamar("GET", $"clientes/{casos}/estado-cuenta/pdf");
        var paginas = System.Text.RegularExpressions.Regex.Matches(System.Text.Encoding.Latin1.GetString(pdfLargo.Bytes), @"/Type\s*/Page[^s]").Count;
        Check(EsPdf(pdfLargo) && paginas >= 2, $"El PDF con muchos movimientos ocupa varias hojas ({paginas})");
    }

    /// <summary>
    /// Una nota con más líneas de las que caben en una hoja: antes se cortaba sin avisar (se perdían productos).
    /// Ahora sigue en otra hoja con el encabezado de la tabla repetido. Se llama por reflexión porque el PDF es interno.
    /// </summary>
    private static void PdfNotaVentaLarga()
    {
        var nota = new SGCP.Api.Dominio.Entidades.NotaVenta
        {
            Numero = 7, Codigo = "NV-000007", NombreCliente = "Cliente de prueba", DocumentoCliente = "", DireccionCliente = "",
            Fecha = DateTime.UtcNow, Anulada = true, MotivoAnulacion = "Prueba de nota anulada larga"
        };
        for (var i = 1; i <= 60; i++)
            nota.Lineas.Add(new SGCP.Api.Dominio.Entidades.NotaVentaLinea
            {
                Orden = i, Cantidad = 1.5m, Unidad = "kg", PrecioUnitario = 20, Subtotal = 30,
                Concepto = i == 3 ? "Costilla de cerdo ahumada en trozos especiales para parrilla familiar con hueso y sin piel · pedido PED-000123" : $"Producto {i:00} · pedido PED-000123"
            });
        nota.Total = nota.Lineas.Sum(x => x.Subtotal);
        var tipo = typeof(SGCP.Api.Comun.HoraBolivia).Assembly.GetType("SGCP.Api.Servicios.PdfNotaVenta")!;
        var negocio = new SGCP.Api.Servicios.DatosNegocio("", "", "");
        // El último argumento es el seguimiento (código y enlace) para el QR; por reflexión los opcionales se pasan explícitos.
        var bytes = (byte[])tipo.GetMethod("Crear")!.Invoke(null, [nota, "PED-000123", DateTime.UtcNow, 0m, nota.Total, negocio, null])!;
        var paginas = System.Text.RegularExpressions.Regex.Matches(System.Text.Encoding.Latin1.GetString(bytes), @"/Type\s*/Page[^s]").Count;
        if (Environment.GetEnvironmentVariable("SGCP_PDF_NOTA_LARGA") is { Length: > 0 } salida) File.WriteAllBytes(salida, bytes);
        Check(bytes.AsSpan(0, 5).SequenceEqual("%PDF-"u8) && paginas >= 2, $"Una nota de 60 líneas sigue en otra hoja en lugar de cortarse ({paginas} hojas)");
        nota.Anulada = false;
        (string, string)? seguimiento = ("7KQ2MX9PRDTA4HZW", "https://sgcp.bo/Seguimiento/7KQ2MX9PRDTA4HZW");
        var conQr = (byte[])tipo.GetMethod("Crear")!.Invoke(null, [nota, "PED-000123", DateTime.UtcNow, 0m, nota.Total, negocio, seguimiento])!;
        var paginasQr = System.Text.RegularExpressions.Regex.Matches(System.Text.Encoding.Latin1.GetString(conQr), @"/Type\s*/Page[^s]").Count;
        Check(conQr.AsSpan(0, 5).SequenceEqual("%PDF-"u8) && paginasQr == paginas && conQr.Length > bytes.Length,
            "Con el seguimiento, la nota larga lleva el QR al pie de la última hoja sin agregar hojas");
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
