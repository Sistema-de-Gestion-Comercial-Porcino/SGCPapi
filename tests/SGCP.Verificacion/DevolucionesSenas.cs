using System.Net.Http.Json;
using System.Text.Json.Nodes;
using SGCP.Api.Comun;

public static class DevolucionesSenas
{
    public static async Task Ejecutar(HttpClient http, string producto, string cliente, string senaAplicada, IReadOnlyDictionary<string, string> sesiones)
    {
        int numero = 0;
        void Check(bool bien, string nombre)
        {
            if (!bien) throw new Exception("FALLÓ devolución: " + nombre);
            Console.WriteLine($"OK DEVOLUCIÓN {++numero} · {nombre}");
        }
        async Task<(int Estado, JsonNode Json)> Call(string metodo, string ruta, object? cuerpo = null)
        {
            using var req = new HttpRequestMessage(new HttpMethod(metodo), ruta);
            if (cuerpo is not null) req.Content = JsonContent.Create(cuerpo);
            using var res = await http.SendAsync(req);
            var text = await res.Content.ReadAsStringAsync();
            if ((int)res.StatusCode >= 500) throw new Exception($"Devolución {metodo} {ruta}: {text}");
            return ((int)res.StatusCode, string.IsNullOrWhiteSpace(text) ? new JsonObject() : JsonNode.Parse(text)!);
        }
        async Task<JsonNode> Ok(string metodo, string ruta, object? cuerpo = null)
        {
            var r = await Call(metodo, ruta, cuerpo);
            if (r.Estado >= 300) throw new Exception($"Devolución {metodo} {ruta}: {r.Estado} {r.Json}");
            return r.Json;
        }
        decimal Valor(JsonNode j, string a, string b) => j[a]![b]!.GetValue<decimal>();
        decimal Dia(JsonNode j, DateOnly dia) => j["serie"]!.AsArray().Single(x => x!["fecha"]!.ToString() == dia.ToString("yyyy-MM-dd"))!["cobrado"]!.GetValue<decimal>();
        decimal Medio(JsonNode j, string medio) => j["cobrado"]!["medios"]!.AsArray().Single(x => x!["medio"]!.ToString() == medio)!["importe"]!.GetValue<decimal>();
        var cotizacion = (await Ok("POST", "cotizaciones", new { clienteId = cliente, canal = "LOCAL", vigenteHasta = DateTime.UtcNow.AddDays(2), detalles = new[] { new { productoId = producto, cantidad = 10, unidad = "kg", precioUnitario = 20 } } }))["id"]!.ToString();
        await Ok("POST", $"cotizaciones/{cotizacion}/presentar");
        await Ok("POST", $"cotizaciones/{cotizacion}/aceptar");
        var pedido = (await Ok("POST", "pedidos", new { cotizacionId = cotizacion, fechaComprometida = DateTime.UtcNow.AddDays(1), condicionPago = "CONTADO" }))["id"]!.ToString();
        var ayer = HoraBolivia.Dia(DateTime.UtcNow).AddDays(-1);
        var fechaRecepcion = HoraBolivia.InicioUtc(ayer).AddHours(12);
        async Task<string> Sena(string referencia, decimal importe, DateTime fecha) => (await Ok("POST", "senas", new { pedidoId = pedido, referenciaUnica = referencia, importe, fecha, medio = "QR" }))["id"]!.ToString();
        var sena = await Sena("VIC-DEV-ORIGINAL", 40, fechaRecepcion);
        var ruta = $"senas/{sena}/resolver";
        object Devolucion(decimal? importe = 25, DateTime? fecha = null, string? medio = "Transferencia", string? referencia = "VIC-RECIBO-DEV") =>
            new { motivo = "Devolución parcial acordada; el resto se resuelve según el acuerdo del cliente.", importeDevuelto = importe, fechaDevolucion = fecha ?? DateTime.UtcNow, medioDevolucion = medio, referenciaDevolucion = referencia };
        async Task Error(object cuerpo, string campo)
        {
            var r = await Call("POST", ruta, cuerpo);
            Check(r.Estado == 400 && r.Json["detalles"]!.AsArray().Any(x => x!["campo"]!.ToString() == campo), "Rechaza devolución inválida en " + campo);
        }
        await Error(Devolucion(0), "ImporteDevuelto");
        await Error(Devolucion(-1), "ImporteDevuelto");
        await Error(Devolucion(0.001m), "ImporteDevuelto");
        await Error(Devolucion(41), "ImporteDevuelto");
        await Error(Devolucion(null), "ImporteDevuelto");
        await Error(Devolucion(fecha: fechaRecepcion.AddSeconds(-1)), "FechaDevolucion");
        await Error(Devolucion(fecha: DateTime.UtcNow.AddDays(1)), "FechaDevolucion");
        await Error(new { motivo = "Falta fecha", importeDevuelto = 10, medioDevolucion = "QR", referenciaDevolucion = "Sin fecha" }, "FechaDevolucion");
        await Error(Devolucion(medio: " "), "MedioDevolucion");
        await Error(Devolucion(referencia: " "), "ReferenciaDevolucion");
        await Error(new { motivo = " ", importeDevuelto = 10 }, "Motivo");
        var pendiente = (await Ok("GET", $"senas?pedidoId={pedido}"))["elementos"]!.AsArray().Single(x => x!["id"]!.ToString() == sena)!;
        Check(pendiente["resueltaEn"] is null && pendiente["importeDevuelto"] is null, "Las validaciones no cierran ni modifican la seña");
        var admin = http.DefaultRequestHeaders.Authorization;
        try
        {
            foreach (var login in new[] { "vic.almacen", "vic.administrador", "vic.comprador" })
            {
                http.DefaultRequestHeaders.Authorization = new("Bearer", sesiones[login]);
                Check((await Call("POST", ruta, Devolucion())).Estado == 403, login + " no puede registrar devoluciones sin permiso");
                http.DefaultRequestHeaders.Authorization = admin;
            }
        }
        finally { http.DefaultRequestHeaders.Authorization = admin; }
        var aplicada = await Call("POST", $"senas/{senaAplicada}/resolver", Devolucion(1));
        Check(aplicada.Estado == 409 && aplicada.Json["codigo"]!.ToString() == "SENA_APLICADA", "Una seña aplicada no admite devolución ni altera la deuda");
        var antes = await Ok("GET", "tablero");
        var saldos = await Ok("GET", $"saldos?pedidoId={pedido}");
        var entradasOriginal = Valor(antes, "cobrado", "entradas");
        await Ok("POST", ruta, Devolucion());
        var despues = await Ok("GET", "tablero");
        Check(Valor(despues, "cobrado", "hoy") == Valor(antes, "cobrado", "hoy") - 25
            && Valor(despues, "cobrado", "devoluciones") == Valor(antes, "cobrado", "devoluciones") + 25
            && Valor(despues, "cobrado", "entradas") == entradasOriginal, "El tablero separa entradas y devoluciones, y resta 25 en el neto de hoy");
        Check(Dia(despues, ayer) == Dia(antes, ayer), "La devolución de hoy no reescribe el cobro de ayer");
        Check(Medio(despues, "Transferencia") == Medio(antes, "Transferencia") - 25 && Medio(despues, "QR") == Medio(antes, "QR"), "Resta por el medio real de devolución, aunque se recibió por QR");
        Check((await Ok("GET", $"saldos?pedidoId={pedido}"))["total"]!.GetValue<decimal>() == saldos["total"]!.GetValue<decimal>(), "Devolver una seña sin aplicar no cambia el saldo de cargos");
        var resuelta = (await Ok("GET", $"senas?pedidoId={pedido}"))["elementos"]!.AsArray().Single(x => x!["id"]!.ToString() == sena)!;
        Check(resuelta["importeDevuelto"]!.GetValue<decimal>() == 25 && resuelta["medioDevolucion"]!.ToString() == "Transferencia"
            && resuelta["referenciaDevolucion"]!.ToString() == "VIC-RECIBO-DEV" && !string.IsNullOrWhiteSpace(resuelta["responsableDevolucion"]?.ToString())
            && resuelta["fechaDevolucion"] is not null && resuelta["acuerdoResolucion"] is not null, "Conserva importe, fecha, medio, comprobante, responsable y acuerdo");
        var pago = (await Ok("GET", $"pagos?clienteId={cliente}&tamanoPagina=100"))["elementos"]!.AsArray().Single(x => x!["id"]!.ToString() == resuelta["pagoId"]!.ToString())!;
        Check(pago["importe"]!.GetValue<decimal>() == 40 && !pago["anulado"]!.GetValue<bool>() && pago["importeDevuelto"]!.GetValue<decimal>() == 25,
            "El pago original mantiene su importe; Cobranza informa la devolución aparte");
        Check((await Call("POST", ruta, Devolucion())).Estado == 409 && Valor(await Ok("GET", "tablero"), "cobrado", "hoy") == Valor(despues, "cobrado", "hoy"), "Repetir la solicitud no devuelve dos veces");
        var cargo = (await Ok("GET", $"cargos?pedidoId={pedido}"))["elementos"]!.AsArray()[0]!["id"]!.ToString();
        Check((await Call("POST", $"senas/{sena}/aplicar", new { cargoId = cargo })).Estado == 409, "Una seña devuelta no puede aplicarse después");
        var soloAcuerdo = await Sena("VIC-DEV-SOLO-ACUERDO", 15, DateTime.UtcNow);
        var antesAcuerdo = await Ok("GET", "tablero");
        await Ok("POST", $"senas/{soloAcuerdo}/resolver", new { motivo = "Acuerdo antiguo, sin devolución efectuada" });
        var legacy = (await Ok("GET", $"senas?pedidoId={pedido}"))["elementos"]!.AsArray().Single(x => x!["id"]!.ToString() == soloAcuerdo)!;
        Check(legacy["estado"]!.ToString() == "RESUELTA" && legacy["importeDevuelto"] is null && legacy["fechaDevolucion"] is null
            && Valor(await Ok("GET", "tablero"), "cobrado", "hoy") == Valor(antesAcuerdo, "cobrado", "hoy"), "El contrato anterior de solo acuerdo sigue funcionando sin inventar una devolución");
        var simultanea = await Sena("VIC-DEV-CONCURRENTE", 8, DateTime.UtcNow);
        var antesDoble = await Ok("GET", "tablero");
        var dobles = await Task.WhenAll(Call("POST", $"senas/{simultanea}/resolver", Devolucion(8)), Call("POST", $"senas/{simultanea}/resolver", Devolucion(8)));
        Check(dobles.Count(x => x.Estado == 204) == 1 && dobles.Count(x => x.Estado == 409) == 1
            && Valor(await Ok("GET", "tablero"), "cobrado", "hoy") == Valor(antesDoble, "cobrado", "hoy") - 8, "Dos solicitudes simultáneas registran una única devolución");
        var anterior = await Sena("VIC-DEV-2330", 30, fechaRecepcion.AddDays(-1));
        var antesTarde = await Ok("GET", "tablero");
        await Ok("POST", $"senas/{anterior}/resolver", Devolucion(10, HoraBolivia.InicioUtc(ayer.AddDays(1)).AddMinutes(-30)));
        var despuesTarde = await Ok("GET", "tablero");
        Check(Dia(despuesTarde, ayer) == Dia(antesTarde, ayer) - 10 && Valor(despuesTarde, "cobrado", "hoy") == Valor(antesTarde, "cobrado", "hoy"), "Una devolución a las 23:30 de Bolivia descuenta ese día y no el siguiente UTC");
        var filtro = await Ok("GET", $"tablero?desde={ayer:yyyy-MM-dd}&hasta={ayer:yyyy-MM-dd}");
        Check(Dia(filtro, ayer) == Dia(despuesTarde, ayer), "El filtro histórico incluye la devolución y conserva el neto del día");
        var antesEliminar = await Ok("GET", "tablero");
        await Ok("DELETE", $"senas/{sena}?motivo=Ocultar%20se%C3%B1a%20resuelta%20de%20la%20lista");
        var despuesEliminar = await Ok("GET", "tablero");
        var visibles = (await Ok("GET", $"senas?pedidoId={pedido}"))["elementos"]!.AsArray();
        Check(!visibles.Any(x => x!["id"]!.ToString() == sena)
            && Valor(despuesEliminar, "cobrado", "hoy") == Valor(antesEliminar, "cobrado", "hoy")
            && Valor(despuesEliminar, "cobrado", "devoluciones") == Valor(antesEliminar, "cobrado", "devoluciones")
            && Dia(despuesEliminar, ayer) == Dia(antesEliminar, ayer), "La eliminación lógica oculta la seña, pero conserva el cobro y su devolución en el tablero");
        // Permite completar también el recorrido real desde el navegador sobre la base sintética.
        await Sena("VIC-DEV-PARA-WEB", 20, fechaRecepcion);
        Console.WriteLine($"RESULTADO DEVOLUCIONES: {numero} comprobaciones correctas.");
    }
}
