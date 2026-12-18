using System.Net.Http.Json;
using System.Text.Json.Nodes;

public static class AlertasCamarasVerificacion
{
    public static async Task Ejecutar(HttpClient http, string productoKg, string productoG, string productoUnidad, IReadOnlyDictionary<string, string> sesiones)
    {
        var original = http.DefaultRequestHeaders.Authorization;
        int numero = 0, secuencia = 0;
        void Check(bool bien, string nombre)
        {
            if (!bien) throw new Exception("FALLÓ ALERTAS CÁMARAS: " + nombre);
            Console.WriteLine($"OK ALERTAS CÁMARAS {++numero} · {nombre}");
        }
        async Task<JsonNode> Ok(string metodo, string ruta, object? cuerpo = null)
        {
            using var req = new HttpRequestMessage(new HttpMethod(metodo), ruta);
            if (cuerpo is not null) req.Content = JsonContent.Create(cuerpo);
            using var res = await http.SendAsync(req);
            var texto = await res.Content.ReadAsStringAsync();
            if (!res.IsSuccessStatusCode) throw new Exception($"Alertas {metodo} {ruta}: {(int)res.StatusCode} {texto}");
            return string.IsNullOrWhiteSpace(texto) ? new JsonObject() : JsonNode.Parse(texto)!;
        }
        async Task<string> Camara(string codigo, string nombre, decimal capacidad = 100, string tipo = "REFRIGERACION", decimal? minima = 0, decimal? maxima = 4) =>
            (await Ok("POST", "camaras", new { codigo, nombre, tipo, capacidadKg = capacidad, temperaturaMinima = minima, temperaturaMaxima = maxima }))["id"]!.ToString();
        async Task<(string Lote, string Existencia)> Entrada(string camara, string producto, string unidad, decimal cantidad)
        {
            var codigo = "VIC-ALERTA-" + ++secuencia;
            var lote = (await Ok("POST", "lotes/externos", new { productoId = producto, codigo, referencia = codigo, procedencia = "Prueba aislada", fechaProduccion = DateTime.UtcNow.AddDays(-1), vencimiento = DateTime.UtcNow.AddDays(10) }))["id"]!.ToString();
            var pesaje = (await Ok("POST", "pesajes", unidad == "unidad"
                ? new { loteId = lote, cantidad, unidad, observacion = "Prueba de ocupación" }
                : (object)new { loteId = lote, pesoBruto = cantidad, tara = 0, unidad, observacion = "Prueba de ocupación" }))["id"]!.ToString();
            await Ok("POST", "entradas-inventario", new { pesajeId = pesaje, camaraId = camara });
            var existencia = (await Ok("GET", $"existencias?productoId={producto}&tamanoPagina=100"))["elementos"]!.AsArray()
                .Single(x => x!["loteId"]!.ToString() == lote)!["id"]!.ToString();
            return (lote, existencia);
        }
        async Task<string> Lectura(string camara, decimal temperatura, DateTime fecha, string evaluacion = "APTO") =>
            (await Ok("POST", "controles-frio", new { camaraId = camara, temperatura, fecha, evaluacion,
                inicioFalla = evaluacion == "RECHAZADO" ? fecha.AddMinutes(-1) : (DateTime?)null, observacion = "Lectura sintética de verificación" }))["id"]!.ToString();
        JsonNode? Alerta(JsonNode tablero, string camara, string tipo) => tablero["alertas"]!.AsArray()
            .SingleOrDefault(x => x!["tipo"]!.ToString() == tipo && x["ruta"]!.ToString() == "/Camaras/Detalle/" + camara);
        const string ocupacion = "CAMARA_OCUPACION_ALTA", temperaturaFuera = "CAMARA_FUERA_DE_RANGO";
        try
        {
            var mixta = await Camara("VIC-ALERTA-MIXTA", "Cámara mixta de alertas");
            var termica = await Camara("VIC-ALERTA-FRIO", "Cámara térmica de alertas");
            var ambiente = await Camara("VIC-ALERTA-AMBIENTE", "Almacén ambiente de alertas", tipo: "AMBIENTE", minima: null, maxima: null);
            var otra = await Camara("VIC-ALERTA-OTRO", "Cámara con otro rango", minima: 10, maxima: 20);
            var inicial = await Ok("GET", "tablero");
            Check(inicial["camarasDisponibles"]!.GetValue<bool>() && Alerta(inicial, termica, temperaturaFuera) is null, "La gestión está disponible sin inventar alertas de cámaras sin lectura");
            var fisica = await Entrada(mixta, productoKg, "kg", 89);
            await Entrada(mixta, productoG, "g", 500);
            await Entrada(mixta, productoUnidad, "unidad", 5);
            var bajo = await Ok("GET", "tablero");
            Check(Alerta(bajo, mixta, ocupacion) is null, "89,5 kg y cinco unidades no disparan la alerta del 90 %");
            await Entrada(mixta, productoG, "g", 499);
            Check(Alerta(await Ok("GET", "tablero"), mixta, ocupacion) is null, "89,999 % no alerta por un redondeo de pantalla");
            await Entrada(mixta, productoG, "g", 1);
            var lleno = await Ok("GET", "tablero");
            var alerta = Alerta(lleno, mixta, ocupacion);
            Check(alerta is not null && alerta["gravedad"]!.ToString() == "media" && alerta["detalle"]!.ToString().Contains("5 unidades aparte"), "El 90 % exacto genera aviso y conserva las unidades separadas");
            var capacidad = await Ok("GET", $"camaras/{mixta}/ocupacion");
            Check(capacidad["kgOcupados"]!.GetValue<decimal>() == 90 && capacidad["porcentaje"]!.GetValue<decimal>() == 90, "El tablero y el cálculo de Sebastián coinciden en kg y porcentaje");
            var cliente = (await Ok("GET", "clientes?busqueda=Cliente%20Victor%20tablero"))["elementos"]!.AsArray().Single()!["id"]!.ToString();
            var cotizacion = (await Ok("POST", "cotizaciones", new { clienteId = cliente, canal = "LOCAL", vigenteHasta = DateTime.UtcNow.AddDays(2), detalles = new[] { new { productoId = productoKg, cantidad = 10, unidad = "kg", precioUnitario = 20 } } }))["id"]!.ToString();
            await Ok("POST", $"cotizaciones/{cotizacion}/presentar");
            await Ok("POST", $"cotizaciones/{cotizacion}/aceptar");
            var pedido = (await Ok("POST", "pedidos", new { cotizacionId = cotizacion, fechaComprometida = DateTime.UtcNow.AddDays(1), condicionPago = "CONTADO" }))["id"]!.ToString();
            var detalle = (await Ok("GET", "pedidos/" + pedido))["detalles"]!.AsArray().Single()!["id"]!.ToString();
            // Sprint 6: con stock en la cámara, la confirmación reserva sola los 10 kg.
            Check((await Ok("GET", "pedidos/" + pedido))["detalles"]!.AsArray().Single()!["reservado"]!.GetValue<decimal>() == 10, "La confirmación reserva sola el stock que hay");
            Check(Alerta(await Ok("GET", "tablero"), mixta, ocupacion) is not null, "Reservar stock no libera espacio físico de una cámara");

            var fecha = DateTime.UtcNow.AddMinutes(-10);
            await Lectura(termica, 9, fecha.AddSeconds(10));
            var caliente = await Ok("GET", "tablero");
            Check(Alerta(caliente, termica, temperaturaFuera)?["gravedad"]!.ToString() == "alta", "La última lectura sobre el máximo genera alerta de frío");
            await Lectura(termica, 2, fecha.AddSeconds(5));
            Check(Alerta(await Ok("GET", "tablero"), termica, temperaturaFuera) is not null, "Registrar después una lectura antigua no reemplaza la más reciente");
            await Lectura(termica, 4, fecha.AddSeconds(20));
            Check(Alerta(await Ok("GET", "tablero"), termica, temperaturaFuera) is null, "Una nueva lectura en el máximo permitido retira la alerta anterior");
            await Lectura(termica, -0.01m, fecha.AddSeconds(30));
            Check(Alerta(await Ok("GET", "tablero"), termica, temperaturaFuera) is not null, "Una lectura bajo el mínimo también genera alerta");
            await Lectura(termica, 0, fecha.AddSeconds(40));
            Check(Alerta(await Ok("GET", "tablero"), termica, temperaturaFuera) is null, "El mínimo exacto es una lectura dentro del rango");
            var eliminada = await Lectura(termica, 8, fecha.AddSeconds(50), "RECHAZADO");
            await Ok("DELETE", $"controles-frio/{eliminada}?motivo=Lectura%20de%20prueba%20incorrecta");
            Check(Alerta(await Ok("GET", "tablero"), termica, temperaturaFuera) is null, "Un control en la papelera no se usa como última lectura vigente");
            await Lectura(ambiente, 25, fecha);
            Check(Alerta(await Ok("GET", "tablero"), ambiente, temperaturaFuera) is null, "AMBIENTE no usa límites sanitarios inventados");
            await Lectura(otra, 15, fecha);
            Check(Alerta(await Ok("GET", "tablero"), otra, temperaturaFuera) is null, "Se usa el rango de cada cámara y no uno fijo global");
            await Lectura(otra, 21, fecha.AddSeconds(1));
            Check(Alerta(await Ok("GET", "tablero"), otra, temperaturaFuera) is not null, "El aviso respeta también el máximo de la segunda cámara");
            await Ok("DELETE", $"camaras/{otra}?motivo=Retirada%20de%20prueba");
            Check(Alerta(await Ok("GET", "tablero"), otra, temperaturaFuera) is null, "Las cámaras eliminadas con historial quedan fuera de las alertas");

            // Dejar una alerta real de cada tipo para el recorrido posterior en navegador.
            await Lectura(termica, 9, fecha.AddSeconds(60));
            foreach (var login in new[] { "vic.almacen", "vic.administrador", "vic.propietario" })
            {
                http.DefaultRequestHeaders.Authorization = new("Bearer", sesiones[login]);
                var vista = await Ok("GET", "tablero");
                Check(vista["camarasDisponibles"]!.GetValue<bool>() && Alerta(vista, mixta, ocupacion) is not null && Alerta(vista, termica, temperaturaFuera) is not null,
                    login + " ve las alertas con permiso de inventario");
            }
            http.DefaultRequestHeaders.Authorization = new("Bearer", sesiones["vic.finanzas"]);
            var finanzas = await Ok("GET", "tablero");
            Check(finanzas["alertas"] is null && finanzas["inventario"] is null && !finanzas["camarasDisponibles"]!.GetValue<bool>(), "Finanzas no recibe información de cámaras ni alertas de almacén");
            http.DefaultRequestHeaders.Authorization = new("Bearer", sesiones["vic.comprador"]);
            using var denegado = await http.GetAsync("tablero");
            Check((int)denegado.StatusCode == 403, "El comprador sigue sin acceso al tablero interno con cámaras");
            http.DefaultRequestHeaders.Authorization = original;
            var existencias = (await Ok("GET", $"existencias?camaraId={mixta}&tamanoPagina=100"))["elementos"]!.AsArray();
            Check(existencias.Single(x => x!["id"]!.ToString() == fisica.Existencia)!["cantidadFisica"]!.GetValue<decimal>() == 89,
                "Consultar alertas no consume stock ni modifica el estado de las existencias");
            var fuera = Alerta(await Ok("GET", "tablero"), termica, temperaturaFuera)!;
            var fechaBolivia = SGCP.Api.Comun.HoraBolivia.Dia(fecha.AddSeconds(60)).ToString("dd/MM/yyyy");
            Check(fuera["detalle"]!.ToString().Contains(fechaBolivia) && fuera["detalle"]!.ToString().Contains("Bolivia"), "La fecha de la última lectura se informa en hora de Bolivia");
            Console.WriteLine($"RESULTADO ALERTAS CÁMARAS: {numero} comprobaciones correctas.");
        }
        finally { http.DefaultRequestHeaders.Authorization = original; }
    }
}
