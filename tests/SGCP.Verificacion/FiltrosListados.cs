using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

/// <summary>
/// Sprint 6 · Filtros de los listados que antes solo paginaban: transportes, rutas, entregas, conflictos, frío, órdenes de
/// producción, pesajes, entradas y movimientos aceptan búsqueda (y estado o fechas según el caso), cuentan solo lo filtrado y
/// rechazan un rango de fechas al revés.
/// </summary>
public static class FiltrosListados
{
    public static async Task Ejecutar(HttpClient http)
    {
        var numero = 0;
        void Check(bool valor, string texto)
        {
            if (!valor) throw new Exception("FALLÓ FILTROS: " + texto);
            Console.WriteLine($"OK FILTROS {++numero} · {texto}");
        }
        var token = (await (await http.PostAsJsonAsync("auth/login", new { login = "admin", clave = "Prueba-local-2026!" })).Content.ReadFromJsonAsync<JsonNode>())!["token"]!.ToString();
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
        async Task<JsonNode> Ok(string ruta)
        {
            var r = await Call("GET", ruta);
            if (r.Estado >= 300) throw new Exception($"FILTROS GET {ruta}: {r.Estado} {r.Json}");
            return r.Json!;
        }
        int Total(JsonNode j) => j["totalRegistros"]!.GetValue<int>();

        // Dos transportes propios: la búsqueda encuentra uno por su placa y el estado separa activos de inactivos.
        async Task<string> Transporte(string codigo, string placa) => (await Call("POST", "transportes",
            new { codigo, modalidad = "PROPIO", transportista = "Filtros", contacto = "70000099", placa, descripcionVehiculo = "Furgón", conservacion = "Refrigerado" })).Json!["id"]!.ToString();
        var uno = await Transporte("FILT-T1", "FIL-111");
        var dos = await Transporte("FILT-T2", "FIL-222");
        await Call("POST", $"transportes/{dos}/estado", new { activo = false });
        var porPlaca = await Ok("transportes?busqueda=FIL-111");
        Check(Total(porPlaca) == 1 && porPlaca["elementos"]![0]!["id"]!.ToString() == uno, "Transportes: buscar por placa trae solo ese vehículo");
        var inactivos = (await Ok("transportes?busqueda=FILT-&activo=false"))["elementos"]!.AsArray();
        Check(inactivos.Count == 1 && inactivos[0]!["id"]!.ToString() == dos, "Transportes: el filtro de estado separa los inactivos");

        // Cada listado acepta búsqueda: un texto que no existe deja la lista vacía y el total en cero.
        var listados = new[] { "transportes", "rutas", "entregas", "recepciones/conflictos", "controles-frio", "ordenes-produccion", "pesajes", "entradas-inventario", "movimientos-stock" };
        var vacios = 0;
        foreach (var l in listados)
            if (Total(await Ok($"{l}?busqueda=zz-no-existe-zz")) == 0) vacios++;
        Check(vacios == listados.Length, $"Los {listados.Length} listados que solo paginaban aceptan búsqueda y cuentan solo lo que coincide");

        // Fechas: un rango al revés se rechaza en castellano; uno válido se acepta.
        var alReves = await Call("GET", "entregas?desde=2026-12-31&hasta=2026-01-01");
        Check(alReves.Estado == 400 && alReves.Json?["codigo"]?.ToString() == "FILTRO_INVALIDO", "Un rango de fechas al revés se rechaza con FILTRO_INVALIDO");
        var conFechas = 0;
        foreach (var l in new[] { "rutas", "entregas", "controles-frio", "ordenes-produccion", "pesajes", "entradas-inventario", "movimientos-stock" })
            if ((await Call("GET", $"{l}?desde=2020-01-01&hasta=2099-12-31")).Estado == 200) conFechas++;
        Check(conFechas == 7, "Los listados con fecha aceptan desde y hasta");

        // Estado y tipo: cada fila devuelta cumple el filtro.
        var confirmadas = (await Ok("ordenes-produccion?estado=CONFIRMADA&tamanoPagina=100"))["elementos"]!.AsArray();
        var entregadas = (await Ok("entregas?estado=ENTREGADA&tamanoPagina=100"))["elementos"]!.AsArray();
        var retiros = (await Ok("entregas?modalidad=RETIRO_LOCAL&tamanoPagina=100"))["elementos"]!.AsArray();
        Check(confirmadas.All(x => x!["estado"]!.ToString() == "CONFIRMADA") && entregadas.All(x => x!["estado"]!.ToString() == "ENTREGADA")
            && retiros.All(x => x!["modalidad"]!.ToString() == "RETIRO_LOCAL"),
            $"Órdenes por estado ({confirmadas.Count}), entregas por estado ({entregadas.Count}) y por modalidad ({retiros.Count}): todas cumplen el filtro");
        var todasEntradas = Total(await Ok("entradas-inventario"));
        var vigentes = Total(await Ok("entradas-inventario?anulada=false"));
        var anuladas = Total(await Ok("entradas-inventario?anulada=true"));
        Check(vigentes + anuladas == todasEntradas, $"Entradas vigentes ({vigentes}) más anuladas ({anuladas}) suman todas ({todasEntradas})");
        Console.WriteLine($"RESULTADO FILTROS: {numero} comprobaciones correctas.");
    }
}
