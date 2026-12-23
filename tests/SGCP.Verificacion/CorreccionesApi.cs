using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

/// <summary>
/// Sprint 6 · Correcciones de la API tras el recorrido completo: la condición de contado la registra la confirmación, el
/// descuento se resta de los productos en Cobranza, el margen estimado resta la oferta, los mensajes de error se leen en
/// castellano y sin rótulos técnicos, y un descuento que deja productos sin ganancia se confirma.
/// </summary>
public static class CorreccionesApi
{
    public static async Task Ejecutar(HttpClient http)
    {
        var numero = 0;
        void Check(bool valor, string texto)
        {
            if (!valor) throw new Exception("FALLÓ CORRECCIONES: " + texto);
            Console.WriteLine($"OK CORRECCIONES {++numero} · {texto}");
        }
        string token = "";
        async Task<(int Estado, JsonNode? Json)> Call(string metodo, string ruta, object? cuerpo = null)
        {
            using var req = new HttpRequestMessage(new HttpMethod(metodo), ruta);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (cuerpo is not null) req.Content = JsonContent.Create(cuerpo);
            using var res = await http.SendAsync(req);
            var contenido = await res.Content.ReadAsStringAsync();
            if ((int)res.StatusCode >= 500) throw new Exception($"{metodo} {ruta}: {contenido}");
            return ((int)res.StatusCode, string.IsNullOrWhiteSpace(contenido) ? null : JsonNode.Parse(contenido));
        }
        async Task<JsonNode> Ok(string metodo, string ruta, object? cuerpo = null)
        {
            var r = await Call(metodo, ruta, cuerpo);
            if (r.Estado >= 300) throw new Exception($"CORRECCIONES {metodo} {ruta}: {r.Estado} {r.Json}");
            return r.Json ?? new JsonObject();
        }
        static string Id(JsonNode j) => j["id"]!.ToString();
        static decimal Dec(JsonNode? j) => j!.GetValue<decimal>();
        string Mensaje((int Estado, JsonNode? Json) r) => r.Json?["mensaje"]?.ToString() ?? "";
        string Codigo((int Estado, JsonNode? Json) r) => r.Json?["codigo"]?.ToString() ?? "";
        static bool EnIngles(string texto) => System.Text.RegularExpressions.Regex.IsMatch(texto, @"\b(The|field|is required|must be|invalid)\b");

        http.DefaultRequestHeaders.Authorization = null;
        token = (await (await http.PostAsJsonAsync("auth/login", new { login = "admin", clave = "Prueba-local-2026!" })).Content.ReadFromJsonAsync<JsonNode>())!["token"]!.ToString();
        var clasificacion = Id(await Ok("POST", "clasificaciones", new { codigo = "CORRCLS", nombre = "Correcciones", familia = "CARNE_FRESCA", descripcion = "Datos sintéticos" }));
        var secuencia = 0;
        async Task<string> Producto(string nombre, decimal costo, decimal precio)
        {
            var id = Id(await Ok("POST", "productos", new { codigo = "CORR" + ++secuencia, nombre, presentacion = "Pieza", unidadVenta = "kg", descripcion = "", clasificacionProductoId = clasificacion }));
            await Ok("POST", $"productos/{id}/precios", new { costoReferencia = costo, precioVenta = precio, vigenteDesde = DateTime.UtcNow.AddDays(-1) });
            return id;
        }
        async Task<string> Cliente(string nombre) => Id(await Ok("POST", "clientes", new
        {
            nombre, tipo = "Restaurante", telefono = "70000070", direccion = "Calle de prueba", identificacionFiscal = "",
            tipoDocumento = "SIN_ESPECIFICAR", condicionHabitual = "CONTADO", observaciones = ""
        }));
        async Task<JsonNode> Pedido(string cliente, string condicion, string? cupon, params (string Producto, decimal Cantidad, decimal Precio)[] lineas)
        {
            var cot = Id(await Ok("POST", "cotizaciones", new
            {
                clienteId = cliente, canal = "WHATSAPP", vigenteHasta = DateTime.UtcNow.AddDays(2), cupon,
                detalles = lineas.Select(l => new { productoId = l.Producto, cantidad = l.Cantidad, unidad = "kg", precioUnitario = l.Precio }).ToArray()
            }));
            await Ok("POST", $"cotizaciones/{cot}/presentar");
            await Ok("POST", $"cotizaciones/{cot}/aceptar");
            return await Ok("POST", "pedidos", new { cotizacionId = cot, fechaComprometida = DateTime.UtcNow.AddDays(1), condicionPago = condicion });
        }

        // Costilla Bs 84 (costo 60) y chorizo Bs 36 (costo 24), con la costilla en oferta al 15 %: el caso de María.
        var costilla = await Producto("Costilla corrección", 30, 42);
        var chorizo = await Producto("Chorizo corrección", 8, 12);
        var hoy = DateTime.UtcNow;
        await Ok("POST", "promociones", new { tipo = "OFERTA", nombre = "Oferta corrección", productoId = costilla, porcentaje = 15m, desde = hoy.AddDays(-1), hasta = hoy.AddDays(3) });

        // 1 · La confirmación al contado deja su condición.
        var maria = await Cliente("María corrección");
        var pedido = await Pedido(maria, "CONTADO", null, (costilla, 2, 42), (chorizo, 3, 12));
        var condiciones = (await Ok("GET", $"pedidos/{Id(pedido)}/condiciones-pago")).AsArray();
        Check(pedido["condicionRegistrada"]!.GetValue<bool>() && condiciones.Count == 1 && condiciones[0]!["modalidad"]!.ToString() == "CONTADO"
            && condiciones[0]!["activa"]!.GetValue<bool>(),
            "Un pedido confirmado al contado queda con su condición de pago sin un segundo paso");
        var credito = await Pedido(maria, "CREDITO_ACORDADO", null, (chorizo, 1, 12));
        Check(!credito["condicionRegistrada"]!.GetValue<bool>() && (await Ok("GET", $"pedidos/{Id(credito)}/condiciones-pago")).AsArray().Count == 0,
            "Un pedido a crédito sigue esperando que Finanzas acuerde el plazo y la garantía");

        // 2 · El descuento se resta de los productos.
        var saldos = await Ok("GET", $"saldos?pedidoId={Id(pedido)}");
        var cargos = saldos["cargos"]!.AsArray();
        JsonNode Cargo(string concepto) => cargos.First(c => c!["concepto"]!.ToString().Contains(concepto))!;
        var cCostilla = Cargo("Costilla");
        var cDescuento = cargos.Single(c => c!["tipo"]!.ToString() == "AJUSTE")!;
        Check(Dec(saldos["total"]) == 107.40m && Dec(cDescuento["importe"]) == -12.60m && Dec(cDescuento["saldo"]) == 0
            && Dec(cCostilla["descontado"]) == 12.60m && Dec(cCostilla["saldo"]) == 71.40m && Dec(Cargo("Chorizo")["saldo"]) == 36,
            "En Cobranza la oferta de Bs 12,60 se resta de la costilla (debe 71,40) y no queda como un cargo suelto; el total sigue en 107,40"
            + (Dec(saldos["total"]) == 107.40m && Dec(cCostilla["saldo"]) == 71.40m ? "" : " " + cargos.ToJsonString()));
        await Ok("POST", "pagos", new { clienteId = maria, importe = 107.40m, fecha = DateTime.UtcNow.AddMinutes(-1), medio = "Efectivo", pedidoId = Id(pedido) });
        var pagado = await Ok("GET", $"saldos?pedidoId={Id(pedido)}");
        Check(Dec(pagado["total"]) == 0 && pagado["cargos"]!.AsArray().All(c => Dec(c!["saldo"]) == 0)
            && Dec(pagado["cargos"]!.AsArray().First(c => c!["concepto"]!.ToString().Contains("Costilla"))!["aplicado"]) == 71.40m,
            "El pago de Bs 107,40 se reparte sobre lo que de verdad se debe: 71,40 a la costilla y 36 al chorizo");

        // 4 · El margen estimado resta la oferta: (84 − 60) + (36 − 24) = 36, menos 12,60 = 23,40.
        Check(Dec((await Ok("GET", $"pedidos/{Id(pedido)}"))["margenEstimadoConfirmado"]) == 23.40m
            && Dec((await Ok("GET", $"pedidos/{Id(pedido)}"))["descuentos"]) == 12.60m,
            "El margen estimado del pedido descuenta la oferta (Bs 36 − 12,60 = 23,40)");

        // 3 · Mensajes en castellano, sin rótulos técnicos.
        var sinDetalles = await Call("POST", "cotizaciones", new { clienteId = maria, canal = "LOCAL", vigenteHasta = DateTime.UtcNow.AddDays(2) });
        Check(sinDetalles.Estado == 400 && !EnIngles(Mensaje(sinDetalles)) && Mensaje(sinDetalles).Contains("producto")
            && !EnIngles(sinDetalles.Json!["detalles"]!.ToJsonString()),
            $"Una cotización sin productos responde en castellano: «{Mensaje(sinDetalles)}»");
        var nombreLargo = await Call("POST", "clasificaciones", new { codigo = "CORRX", nombre = new string('x', 300), familia = "CARNE_FRESCA", descripcion = "" });
        Check(nombreLargo.Estado == 400 && !EnIngles(Mensaje(nombreLargo)) && Mensaje(nombreLargo).Contains("caracteres"),
            $"Un texto demasiado largo dice cuántos caracteres admite: «{Mensaje(nombreLargo)}»");
        var decimales = await Call("POST", $"productos/{costilla}/precios", new { costoReferencia = 30, precioVenta = 43.555m, vigenteDesde = DateTime.UtcNow.AddDays(1) });
        Check(decimales.Estado == 400 && Mensaje(decimales).Length > 0 && !Mensaje(decimales).Contains("seleccionado") && !Mensaje(decimales).Contains("antes de volver a guardar"),
            $"El error de una vigencia no antepone «Vigencia del producto seleccionado»: «{Mensaje(decimales)}»");

        // 5 · Un descuento que deja productos sin ganancia se confirma.
        var grande = new { tipo = "CUPON", nombre = "Cupón grande", codigo = "CORR-GRANDE", porcentaje = 30m, desde = hoy.AddDays(-1), hasta = hoy.AddDays(3), usosMaximos = (int?)null };
        var aviso = await Call("POST", "promociones", grande);
        Check(aviso.Estado == 409 && Codigo(aviso) == "CONFIRMAR_MARGEN" && Mensaje(aviso).Contains("Costilla corrección") && !Mensaje(aviso).Contains("Chorizo corrección"),
            $"Un cupón del 30 % pide confirmación y nombra el producto que quedaría bajo su costo: «{Mensaje(aviso)}»");
        var cupon = Id(await Ok("POST", "promociones", new { grande.tipo, grande.nombre, grande.codigo, grande.porcentaje, grande.desde, grande.hasta, confirmarMargenNoPositivo = true }));
        Check((await Call("PUT", $"promociones/{cupon}", new { grande.tipo, nombre = "Cupón grande renombrado", grande.codigo, grande.porcentaje, grande.desde, grande.hasta })).Estado < 300
            && Codigo(await Call("PUT", $"promociones/{cupon}", new { grande.tipo, grande.nombre, grande.codigo, porcentaje = 60m, grande.desde, grande.hasta })) == "CONFIRMAR_MARGEN",
            "Confirmado, el cupón se crea; cambiarle el nombre no vuelve a preguntar, subirle el descuento sí");
        Check((await Call("POST", "promociones", new { tipo = "CUPON", nombre = "Cupón chico", codigo = "CORR-CHICO", porcentaje = 20m, desde = hoy.AddDays(-1), hasta = hoy.AddDays(3) })).Estado < 300
            && Codigo(await Call("POST", "promociones", new { tipo = "OFERTA", nombre = "Oferta grande", productoId = chorizo, porcentaje = 40m, desde = hoy.AddDays(-1), hasta = hoy.AddDays(3) })) == "CONFIRMAR_MARGEN",
            "Un cupón del 20 % se crea sin preguntar; una oferta que deja el chorizo en su costo también se confirma");
        // El cupón (Bs 24 de Bs 120) es de todo el pedido: se reparte según lo que debe cada producto.
        var conCupon = await Pedido(await Cliente("Cliente cupón corrección"), "CONTADO", "CORR-CHICO", (costilla, 2, 42), (chorizo, 3, 12));
        var repartido = (await Ok("GET", $"saldos?pedidoId={Id(conCupon)}"))["cargos"]!.AsArray();
        decimal Descontado(string concepto) => Dec(repartido.First(c => c!["concepto"]!.ToString().Contains(concepto))!["descontado"]);
        Check(conCupon["descuento"]!["tipo"]!.ToString() == "CUPON" && Descontado("Costilla") == 16.80m && Descontado("Chorizo") == 7.20m
            && repartido.Sum(c => Dec(c!["saldo"])) == 96,
            "Un cupón del 20 % (Bs 24) se reparte según lo que debe cada producto: 16,80 a la costilla y 7,20 al chorizo");
        var ultimos = (await Ok("GET", "resumen"))["ultimosPedidos"]!.AsArray();
        var coinciden = true;
        foreach (var x in ultimos)
        {
            var detalle = await Ok("GET", $"pedidos/{x!["id"]}");
            coinciden &= x["estadoPreparacion"]?.ToString() == detalle["estadoPreparacion"]?.ToString()
                && x["estadoEntrega"]?.ToString() == detalle["estadoEntrega"]?.ToString();
        }
        Check(ultimos.Count > 0 && coinciden,
            "El inicio trae la preparación y la entrega de los últimos pedidos: muestra «Despachado» o «Entregado», no solo «Confirmado»");
        Console.WriteLine($"RESULTADO CORRECCIONES: {numero} comprobaciones correctas.");
    }
}
