using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

/// <summary>
/// Sprint 6 · Catálogo sin señal. El dueño edita en la app sin conexión y sube al recuperar la señal:
/// el precio rige desde que llega (nunca hacia atrás), cada cambio se aplica una sola vez, los choques no pisan el cambio
/// de otra persona, lo que esperó más de 12 horas se confirma y la web con una versión vieja tampoco pisa.
/// </summary>
public static class CatalogoSinSenal
{
    public static async Task Ejecutar(HttpClient http)
    {
        var numero = 0;
        void Check(bool valor, string texto)
        {
            if (!valor) throw new Exception("FALLÓ CATÁLOGO SIN SEÑAL: " + texto);
            Console.WriteLine($"OK SIN SEÑAL {++numero} · {texto}");
        }
        async Task<(int Estado, JsonNode? Json)> Call(string token, string metodo, string ruta, object? cuerpo = null)
        {
            using var req = new HttpRequestMessage(new HttpMethod(metodo), ruta);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (cuerpo is not null) req.Content = JsonContent.Create(cuerpo);
            using var res = await http.SendAsync(req);
            var contenido = await res.Content.ReadAsStringAsync();
            if ((int)res.StatusCode >= 500) throw new Exception($"{metodo} {ruta}: {contenido}");
            return ((int)res.StatusCode, string.IsNullOrWhiteSpace(contenido) ? null : JsonNode.Parse(contenido));
        }
        async Task<JsonNode> Ok(string token, string metodo, string ruta, object? cuerpo = null)
        {
            var r = await Call(token, metodo, ruta, cuerpo);
            if (r.Estado >= 300) throw new Exception($"SIN SEÑAL {metodo} {ruta}: {r.Estado} {r.Json}");
            return r.Json ?? new JsonObject();
        }
        async Task<string> Login(string login, string clave)
        {
            http.DefaultRequestHeaders.Authorization = null;
            var r = await http.PostAsJsonAsync("auth/login", new { login, clave });
            return (await r.Content.ReadFromJsonAsync<JsonNode>())!["token"]!.ToString();
        }
        static string Id(JsonNode j) => j["id"]!.ToString();
        static DateTime Hace(double horas) => DateTime.UtcNow.AddHours(-horas);

        var admin = await Login("admin", "Prueba-local-2026!");
        var roles = (await Ok(admin, "GET", "roles")).AsArray();
        string Rol(string nombre) => Id(roles.Single(x => x!["nombre"]!.ToString() == nombre)!);
        await Ok(admin, "POST", "usuarios", new { nombre = "Dueña sin señal", login = "duena.sinsenal", correo = "duena.sinsenal@prueba.local", telefono = "70000090", clave = "Duena-SinSenal-2026!", roles = new[] { Rol("PROPIETARIO") } });
        await Ok(admin, "POST", "usuarios", new { nombre = "Ventas sin señal", login = "ventas.sinsenal", correo = "ventas.sinsenal@prueba.local", telefono = "70000091", clave = "Ventas-SinSenal-2026!", roles = new[] { Rol("VENTAS") } });
        var duena = await Login("duena.sinsenal", "Duena-SinSenal-2026!");
        var ventas = await Login("ventas.sinsenal", "Ventas-SinSenal-2026!");
        var clasificacion = Id(await Ok(admin, "POST", "clasificaciones", new { codigo = "SSCLS", nombre = "Sin señal", familia = "CARNE_FRESCA", descripcion = "Datos sintéticos" }));
        var costilla = Id(await Ok(admin, "POST", "productos", new { codigo = "SSCOST", nombre = "Costilla sin señal", presentacion = "Pieza", unidadVenta = "kg", descripcion = "", clasificacionProductoId = clasificacion }));
        await Ok(admin, "POST", $"productos/{costilla}/precios", new { costoReferencia = 30, precioVenta = 45, vigenteDesde = DateTime.UtcNow });

        var descarga = await Ok(duena, "GET", "catalogo/sin-senal");
        var producto = descarga["productos"]!.AsArray().Single(x => Id(x!) == costilla)!;
        Check(descarga["plazoHoras"]!.GetValue<int>() == 12 && producto["precioBase"]!.GetValue<decimal>() == 45 && producto["version"]!.GetValue<int>() == 1,
            "La descarga trae el producto con su versión y el precio base que la app mandará al subir");
        Check((await Call(ventas, "GET", "catalogo/sin-senal")).Estado == 403, "Sin catalogo.administrar no se descarga el catálogo para editar");

        // El viernes: el dueño escribe Bs 48 a las 10:00 sin señal; a las 11:00 un cliente pide; a las 13:00 se sube.
        var antesDeSubir = DateTime.UtcNow;
        var precio = new { claveUnica = Guid.NewGuid(), productoId = costilla, tipo = "PRECIO", escritoEn = Hace(3), enviadoEn = DateTime.UtcNow, precioAntes = 45m, precioVenta = 48m };
        var r = await Ok(duena, "POST", "catalogo/cambios", precio);
        Check(r["estado"]!.ToString() == "APLICADO" && r["rigeDesde"]!.GetValue<DateTime>() >= antesDeSubir.AddSeconds(-1),
            "Un precio escrito sin señal hace 3 horas rige desde que llega, no desde que se escribió");
        var historial = (await Ok(duena, "GET", $"productos/{costilla}/precios")).AsArray();
        Check(historial[1]!["precioVenta"]!.GetValue<decimal>() == 45 && historial[1]!["vigenteHasta"]!.GetValue<DateTime>() >= antesDeSubir.AddSeconds(-1)
            && historial[0]!["escritoEn"] is not null && historial[0]!["registradoPor"]!.ToString() == "Dueña sin señal",
            "El historial dice que mientras no se subió regía Bs 45, y guarda a qué hora se escribió y quién lo subió");
        Check((await Ok(duena, "POST", "catalogo/cambios", precio))["estado"]!.ToString() == "YA_APLICADO"
            && (await Ok(duena, "GET", $"productos/{costilla}/precios")).AsArray().Count == historial.Count,
            "Reenviar el mismo cambio (la señal se cortó a mitad) no abre otro precio");

        await Ok(admin, "POST", $"productos/{costilla}/precios", new { costoReferencia = 30, precioVenta = 44, vigenteDesde = DateTime.UtcNow });
        r = await Ok(duena, "POST", "catalogo/cambios", new { claveUnica = Guid.NewGuid(), productoId = costilla, tipo = "PRECIO", escritoEn = Hace(1), enviadoEn = DateTime.UtcNow, precioAntes = 48m, precioVenta = 50m });
        Check(r["estado"]!.ToString() == "CONFLICTO" && r["conflictos"]![0]!["actual"]!.ToString() == "44,00" && r["cambiadoPor"] is not null
            && (await Ok(duena, "GET", $"productos/{costilla}/precios")).AsArray()[0]!["precioVenta"]!.GetValue<decimal>() == 44,
            "Si otra persona cambió el precio mientras tanto, se responde CONFLICTO con los dos precios y no se pisa el suyo");

        var tarde = new { claveUnica = Guid.NewGuid(), productoId = costilla, tipo = "PRECIO", escritoEn = Hace(13), enviadoEn = DateTime.UtcNow, precioAntes = 44m, precioVenta = 47m, sigueValiendo = false };
        Check((await Ok(duena, "POST", "catalogo/cambios", tarde))["estado"]!.ToString() == "CONFIRMAR", "Un cambio que esperó más de 12 horas pide confirmar que sigue valiendo");
        Check((await Ok(duena, "POST", "catalogo/cambios", tarde with { sigueValiendo = true }))["estado"]!.ToString() == "APLICADO", "Confirmado, se aplica");
        Check((await Ok(duena, "POST", "catalogo/cambios", new { claveUnica = Guid.NewGuid(), productoId = costilla, tipo = "PRECIO", escritoEn = Hace(60), enviadoEn = Hace(58), precioAntes = 47m, precioVenta = 46m }))["estado"]!.ToString() == "APLICADO",
            "La espera se mide con el reloj del teléfono: con la hora mal puesta no pide confirmar de más");

        var ficha = await Ok(admin, "GET", $"productos/{costilla}");
        object Peticion(string presentacion, int version) => new { codigo = "SSCOST", nombre = "Costilla sin señal", presentacion, unidadVenta = "kg", descripcion = ficha["descripcion"]!.ToString(), clasificacionProductoId = clasificacion, versionBase = version };
        await Ok(admin, "PUT", $"productos/{costilla}", Peticion("Pieza grande", ficha["version"]!.GetValue<int>()));
        Check((await Call(admin, "PUT", $"productos/{costilla}", Peticion("Pieza vieja", ficha["version"]!.GetValue<int>()))).Json!["codigo"]!.ToString() == "PRODUCTO_CAMBIADO",
            "Guardar desde la web una versión vieja del producto se rechaza con PRODUCTO_CAMBIADO");
        r = await Ok(duena, "POST", "catalogo/cambios", new { claveUnica = Guid.NewGuid(), productoId = costilla, tipo = "EDITAR", escritoEn = Hace(2), enviadoEn = DateTime.UtcNow, antes = new { descripcion = "" }, despues = new { descripcion = "Corte del día" } });
        var juntos = await Ok(admin, "GET", $"productos/{costilla}");
        Check(r["estado"]!.ToString() == "APLICADO" && juntos["presentacion"]!.ToString() == "Pieza grande" && juntos["descripcion"]!.ToString() == "Corte del día",
            "Campos distintos cambiados por dos personas se juntan solos");
        r = await Ok(duena, "POST", "catalogo/cambios", new { claveUnica = Guid.NewGuid(), productoId = costilla, tipo = "EDITAR", escritoEn = Hace(2), enviadoEn = DateTime.UtcNow, antes = new { presentacion = "Pieza" }, despues = new { presentacion = "Pieza chica" } });
        Check(r["estado"]!.ToString() == "CONFLICTO" && r["conflictos"]![0]!["campo"]!.ToString() == "Presentacion"
            && (await Ok(admin, "GET", $"productos/{costilla}"))["presentacion"]!.ToString() == "Pieza grande",
            "El mismo campo cambiado por dos personas es CONFLICTO y no se pisa");

        var nuevo = Guid.NewGuid();
        var crear = new { claveUnica = Guid.NewGuid(), productoId = nuevo, tipo = "CREAR", escritoEn = Hace(1), enviadoEn = DateTime.UtcNow, despues = new { codigo = "SSMAT", nombre = "Matambre sin señal", presentacion = "Pieza", unidadVenta = "kg", descripcion = "", clasificacionProductoId = clasificacion }, precioVenta = 52m, costoReferencia = 35m };
        r = await Ok(duena, "POST", "catalogo/cambios", crear);
        Check(r["estado"]!.ToString() == "APLICADO" && (await Ok(admin, "GET", $"productos/{nuevo}"))["precioVigente"]!["precioVenta"]!.GetValue<decimal>() == 52,
            "Un producto creado sin señal llega con el identificador de la app y su precio");
        Check((await Ok(duena, "POST", "catalogo/cambios", crear))["estado"]!.ToString() == "YA_APLICADO", "Reenviar el producto nuevo no lo crea dos veces");
        Check((await Call(duena, "POST", "catalogo/cambios", crear with { claveUnica = Guid.NewGuid(), productoId = Guid.NewGuid() })).Json!["codigo"]!.ToString() == "CODIGO_DUPLICADO",
            "Otro producto sin señal con un código que ya existe se rechaza con CODIGO_DUPLICADO");

        var futuro = await Ok(duena, "POST", $"productos/{nuevo}/precios", new { costoReferencia = 35, precioVenta = 55, vigenteDesde = Hace(5) });
        Check(Math.Abs((futuro["vigenteDesde"]!.GetValue<DateTime>() - DateTime.UtcNow).TotalMinutes) < 1, "Un precio con inicio en el pasado rige desde que llega");
        Check((await Call(duena, "PUT", $"precios/{Id(futuro)}", new { costoReferencia = 35, precioVenta = 99, vigenteDesde = DateTime.UtcNow })).Json!["codigo"]!.ToString() == "PRECIO_YA_RIGE",
            "Un precio que ya rige no se corrige: se abre otro (PRECIO_YA_RIGE)");
    }
}
