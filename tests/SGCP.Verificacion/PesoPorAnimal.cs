using System.Net.Http.Json;
using System.Text.Json.Nodes;

/// <summary>
/// De un animal no puede salir más peso del que tenía al entrar. Un animal de 100 kg se faenea en cuatro lotes
/// (dos en kg, uno en g y uno por unidad) y se comprueba que la suma de lo pesado no pase de 100 kg.
/// </summary>
public static class PesoPorAnimal
{
    public static async Task Ejecutar(HttpClient http)
    {
        var original = http.DefaultRequestHeaders.Authorization;
        var numero = 0;
        void Check(bool bien, string nombre)
        {
            if (!bien) throw new Exception("FALLÓ PESO POR ANIMAL: " + nombre);
            Console.WriteLine($"OK PESO POR ANIMAL {++numero} · {nombre}");
        }
        async Task<(int Estado, JsonNode? Json)> Call(string metodo, string ruta, object? cuerpo = null)
        {
            using var req = new HttpRequestMessage(new HttpMethod(metodo), ruta);
            if (cuerpo is not null) req.Content = JsonContent.Create(cuerpo);
            using var res = await http.SendAsync(req);
            var texto = await res.Content.ReadAsStringAsync();
            if ((int)res.StatusCode >= 500) throw new Exception($"Peso por animal {metodo} {ruta}: {texto}");
            return ((int)res.StatusCode, string.IsNullOrWhiteSpace(texto) ? null : JsonNode.Parse(texto));
        }
        async Task<JsonNode> Ok(string metodo, string ruta, object? cuerpo = null)
        {
            var r = await Call(metodo, ruta, cuerpo);
            if (r.Estado >= 300) throw new Exception($"Peso por animal {metodo} {ruta}: {r.Estado} {r.Json}");
            return r.Json ?? new JsonObject();
        }
        string Id(JsonNode j) => j["id"]!.ToString();
        try
        {
            // Reutiliza la sesión de admin de Eliminacion: otro login superaría el límite de 40 por minuto y haría fallar a ClientesRest.
            http.DefaultRequestHeaders.Authorization = new("Bearer", Eliminacion.TokenAdmin);

            var clasificacion = Id(await Ok("POST", "clasificaciones", new { codigo = "PAN-CLS", nombre = "Peso animal", familia = "CARNE_FRESCA", descripcion = "" }));
            async Task<string> Producto(string codigo, string unidad) => Id(await Ok("POST", "productos",
                new { codigo, nombre = "Peso animal " + codigo, presentacion = "Prueba", unidadVenta = unidad, descripcion = "", clasificacionProductoId = clasificacion }));
            var pierna = await Producto("PAN-PIERNA", "kg");
            var costilla = await Producto("PAN-COSTILLA", "kg");
            var recorte = await Producto("PAN-RECORTE", "g");
            var patitas = await Producto("PAN-PATITAS", "unidad");

            var animal = Id(await Ok("POST", "animales", new { identificacion = "CERDO-PESO-1", procedencia = "Granja de prueba", proveedor = "Proveedor de prueba", pesoIngreso = 100m }));
            await Ok("POST", $"animales/{animal}/controles-sanitarios", new { resultado = "APROBADO", observacion = "Sin observaciones", fecha = DateTime.UtcNow.AddMinutes(-30) });
            var orden = Id(await Ok("POST", "ordenes-produccion", new { tipo = "FAENEO", animalId = animal, inicioPrevisto = DateTime.UtcNow, finPrevisto = DateTime.UtcNow.AddHours(4), observacion = "Prueba de peso por animal" }));
            await Ok("POST", $"ordenes-produccion/{orden}/iniciar");
            var vence = DateTime.UtcNow.AddDays(10);
            await Ok("POST", $"ordenes-produccion/{orden}/confirmar", new
            {
                resultados = new[]
                {
                    new { productoId = pierna, codigoLote = "PAN-L1", vencimiento = vence },
                    new { productoId = costilla, codigoLote = "PAN-L2", vencimiento = vence },
                    new { productoId = recorte, codigoLote = "PAN-L3", vencimiento = vence },
                    new { productoId = patitas, codigoLote = "PAN-L4", vencimiento = vence }
                }
            });
            var lotes = (await Ok("GET", $"ordenes-produccion/{orden}"))["resultados"]!.AsArray()
                .ToDictionary(x => x!["lote"]!.ToString(), x => x!["loteId"]!.ToString());

            Check(lotes.Count == 4, "La orden de faeneo del animal de 100 kg dejó cuatro lotes");
            await Ok("POST", "pesajes", new { loteId = lotes["PAN-L1"], pesoBruto = 60m, tara = 0.5m, unidad = "kg" });
            Check(true, "Se pesa la pierna: 59,5 kg netos");
            var excede = await Call("POST", "pesajes", new { loteId = lotes["PAN-L2"], pesoBruto = 42m, tara = 0.5m, unidad = "kg" });
            Check(excede.Estado == 400 && excede.Json?["codigo"]?.ToString() == "PESO_SUPERA_ANIMAL",
                "Si la costilla (41,5 kg) haría pasar de 100 kg, se rechaza con PESO_SUPERA_ANIMAL");
            var mensaje = excede.Json?["mensaje"]?.ToString() ?? "";
            Check(mensaje.Contains("CERDO-PESO-1") && mensaje.Contains("100") && mensaje.Contains("59,5"),
                "El mensaje nombra el animal, su peso de ingreso y lo ya pesado");
            Check(excede.Json?["detalles"]?.AsArray().Any(d => d!["campo"]?.ToString() == "PesoBruto") == true,
                "El error se marca en el campo del peso bruto");
            await Ok("POST", "pesajes", new { loteId = lotes["PAN-L2"], pesoBruto = 40m, tara = 0.5m, unidad = "kg" });
            Check(true, "Con 39,5 kg de costilla (99 kg en total) el pesaje se acepta");
            var enGramos = await Call("POST", "pesajes", new { loteId = lotes["PAN-L3"], pesoBruto = 1500m, tara = 0m, unidad = "g" });
            Check(enGramos.Estado == 400 && enGramos.Json?["codigo"]?.ToString() == "PESO_SUPERA_ANIMAL",
                "Un lote en gramos se pasa a kg: 1500 g harían 100,5 kg y se rechaza");
            await Ok("POST", "pesajes", new { loteId = lotes["PAN-L3"], pesoBruto = 1000m, tara = 0m, unidad = "g" });
            Check(true, "Llegar justo al peso de ingreso (100 kg) está permitido");
            await Ok("POST", "pesajes", new { loteId = lotes["PAN-L4"], cantidad = 4m, unidad = "unidad" });
            Check(true, "Un lote por unidad no tiene peso y no cuenta para el límite");
            Console.WriteLine($"RESULTADO PESO POR ANIMAL: {numero} comprobaciones correctas.");
        }
        finally { http.DefaultRequestHeaders.Authorization = original; }
    }
}
