using System.Net.Http.Json;
using System.Text.Json.Nodes;

/// <summary>
/// Pendientes de Sebastián (Enunciado de pendientes, sección 3): cámaras y lugares de almacén. Inicia sesión por su
/// cuenta como admin y deja el encabezado Authorization como lo encontró.
/// </summary>
public static class PendientesSebastian
{
    private static int numero;
    private static HttpClient http = null!;
    private static string sufijo = "";
    private static string productoKg = "";
    private static int camaras;
    private static int productos;
    private static string ultimaClasificacion = "";

    private static void Check(bool valor, string texto)
    {
        if (!valor) throw new Exception("FALLÓ PENDIENTES SEBASTIÁN: " + texto);
        Console.WriteLine($"OK SEBASTIÁN {++numero} · {texto}");
    }

    private static async Task<(int Estado, JsonNode? Json)> Call(string metodo, string ruta, object? cuerpo = null)
    {
        using var req = new HttpRequestMessage(new HttpMethod(metodo), ruta);
        if (cuerpo is not null) req.Content = JsonContent.Create(cuerpo);
        using var res = await http.SendAsync(req);
        var contenido = await res.Content.ReadAsStringAsync();
        if ((int)res.StatusCode >= 500) throw new Exception($"{metodo} {ruta}: {contenido}");
        return ((int)res.StatusCode, string.IsNullOrWhiteSpace(contenido) ? null : JsonNode.Parse(contenido));
    }

    private static async Task<JsonNode> Ok(string metodo, string ruta, object? cuerpo = null)
    {
        var r = await Call(metodo, ruta, cuerpo);
        if (r.Estado >= 300) throw new Exception($"SEBASTIÁN {metodo} {ruta}: {r.Estado} {r.Json}");
        return r.Json ?? new JsonObject();
    }

    private static string Id(JsonNode j) => j["id"]!.ToString();
    private static string Codigo(JsonNode? j) => j?["codigo"]?.ToString() ?? "";
    private static string Mensaje(JsonNode? j) => j?["mensaje"]?.ToString() ?? "";
    private static string Campo(JsonNode? j) => j?["detalles"]?.AsArray().FirstOrDefault()?["campo"]?.ToString() ?? "";

    private static async Task<string> Camara(string nombre, decimal capacidad, string tipo = "REFRIGERACION", decimal? minima = 0, decimal? maxima = 4) =>
        Id(await Ok("POST", "camaras", new { codigo = $"C{sufijo}{++camaras:00}", nombre = nombre + " " + sufijo, tipo, capacidadKg = capacidad, temperaturaMinima = minima, temperaturaMaxima = maxima }));

    public static async Task Ejecutar(HttpClient cliente)
    {
        http = cliente;
        numero = 0;
        camaras = 0;
        productos = 0;
        sufijo = Guid.NewGuid().ToString("N")[..4].ToUpperInvariant();
        var anterior = http.DefaultRequestHeaders.Authorization;
        var login = await Ok("POST", "auth/login", new { login = "admin", clave = "Prueba-local-2026!" });
        http.DefaultRequestHeaders.Authorization = new("Bearer", login["token"]!.ToString());
        try
        {
            productoKg = await Producto("kg");
            await PesajePorUnidad();
            await PesajeEnKg();
            await CamarasAltaEdicionEstado();
            await EntradaSinEspacioEInactiva();
            await RechazoDeUnaCamara();
            await OcupacionYEliminacion();
            await OrdenConProductoNombrado();
            await ConsumoYResultadoConNombre();
        }
        finally
        {
            http.DefaultRequestHeaders.Authorization = anterior;
        }
        Console.WriteLine($"RESULTADO PENDIENTES SEBASTIÁN: {numero} comprobaciones correctas.");
    }

    /// <summary>S-A · un lote por unidad se pesa con una cantidad entera, sin bruto ni tara.</summary>
    private static async Task PesajePorUnidad()
    {
        var cabeza = await Producto("unidad", "DERIVADO", "Cabeza de cerdo " + sufijo);
        var camara = await Camara("Cámara de cabezas", 500);
        var lote = await LoteExterno(cabeza);
        var decimales = await Call("POST", "pesajes", new { loteId = lote, unidad = "unidad", cantidad = 5.5m });
        Check(decimales.Estado == 400 && Codigo(decimales.Json) == "PESAJE_CANTIDAD_INVALIDA" && Campo(decimales.Json) == "Cantidad",
            "Por unidad, 5,5 se rechaza: PESAJE_CANTIDAD_INVALIDA en el campo Cantidad");
        var conPeso = await Call("POST", "pesajes", new { loteId = lote, unidad = "unidad", cantidad = 5m, pesoBruto = 5.5m, tara = 0.5m });
        Check(conPeso.Estado == 400 && Codigo(conPeso.Json) == "PESAJE_UNIDAD_SIN_PESO" && Mensaje(conPeso.Json).Contains("Cabeza de cerdo " + sufijo),
            "Por unidad no se aceptan bruto ni tara: PESAJE_UNIDAD_SIN_PESO con el lote y el producto");
        var pesaje = Id(await Ok("POST", "pesajes", new { loteId = lote, unidad = "unidad", cantidad = 5m }));
        var guardado = (await Ok("GET", $"pesajes?loteId={lote}"))["elementos"]!.AsArray().Single()!;
        Check(guardado["neto"]!.GetValue<decimal>() == 5 && guardado["pesoBruto"]!.GetValue<decimal>() == 5 && guardado["tara"]!.GetValue<decimal>() == 0,
            "Por unidad se guarda neto = bruto = 5 y tara 0");
        await Ok("POST", "entradas-inventario", new { pesajeId = pesaje, camaraId = camara });
        var existencia = (await Ok("GET", $"existencias?camaraId={camara}"))["elementos"]!.AsArray().Single()!;
        Check(existencia["cantidadFisica"]!.GetValue<decimal>() == 5 && existencia["disponible"]!.GetValue<decimal>() == 5 && existencia["unidad"]!.ToString() == "unidad",
            "Al dar entrada hay 5 unidades disponibles, no 5 kg");
    }

    /// <summary>S-A · en kg el pesaje sigue igual: bruto menos tara, y no admite una cantidad.</summary>
    private static async Task PesajeEnKg()
    {
        var lote = await LoteExterno(productoKg);
        var conCantidad = await Call("POST", "pesajes", new { loteId = lote, unidad = "kg", pesoBruto = 12.5m, tara = 0.5m, cantidad = 12m });
        Check(conCantidad.Estado == 400 && Codigo(conCantidad.Json) == "PESAJE_CANTIDAD_NO_CORRESPONDE" && Campo(conCantidad.Json) == "Cantidad",
            "En un lote en kg, enviar Cantidad responde PESAJE_CANTIDAD_NO_CORRESPONDE");
        var taraMala = await Call("POST", "pesajes", new { loteId = lote, unidad = "kg", pesoBruto = 12.5m, tara = 13m });
        Check(taraMala.Estado == 400 && Codigo(taraMala.Json) == "TARA_INVALIDA" && Campo(taraMala.Json) == "Tara",
            "La tara mayor que el bruto sigue rechazada, ahora en el campo Tara y con el lote");
        await Ok("POST", "pesajes", new { loteId = lote, unidad = "kg", pesoBruto = 12.5m, tara = 0.5m });
        var guardado = (await Ok("GET", $"pesajes?loteId={lote}"))["elementos"]!.AsArray().Single()!;
        Check(guardado["neto"]!.GetValue<decimal>() == 12 && guardado["tara"]!.GetValue<decimal>() == 0.5m, "Bruto 12,5 y tara 0,5 dan neto 12 kg, como antes");
    }

    private static async Task CamarasAltaEdicionEstado()
    {
        var c1 = await Camara("Prueba alta", 500);
        var ficha = await Ok("GET", "camaras/" + c1);
        Check(ficha["capacidadKg"]!.GetValue<decimal>() == 500 && ficha["activa"]!.GetValue<bool>(), "Alta de cámara con capacidad y rango");
        var codigo = ficha["codigo"]!.ToString();
        var repetida = await Call("POST", "camaras", new { codigo, nombre = "Otra", tipo = "REFRIGERACION", capacidadKg = 100m, temperaturaMinima = 0m, temperaturaMaxima = 4m });
        Check(repetida.Estado == 409 && Codigo(repetida.Json) == "CAMARA_CODIGO_REPETIDO" && Campo(repetida.Json) == "codigo" && Mensaje(repetida.Json).Contains(codigo),
            "Código repetido: CAMARA_CODIGO_REPETIDO en el campo código");
        var capacidad = await Call("POST", "camaras", new { codigo = "X" + sufijo, nombre = "Sin capacidad", tipo = "AMBIENTE", capacidadKg = 0m });
        Check(capacidad.Estado == 400 && Codigo(capacidad.Json) == "CAMARA_CAPACIDAD_INVALIDA" && Campo(capacidad.Json) == "capacidadKg",
            "Capacidad cero: CAMARA_CAPACIDAD_INVALIDA en el campo capacidad");
        var rango = await Call("POST", "camaras", new { codigo = "Y" + sufijo, nombre = "Rango al revés", tipo = "REFRIGERACION", capacidadKg = 100m, temperaturaMinima = 5m, temperaturaMaxima = 2m });
        Check(rango.Estado == 400 && Codigo(rango.Json) == "CAMARA_RANGO_INVALIDO" && Campo(rango.Json) == "temperaturaMinima" && Mensaje(rango.Json).Contains("Rango al revés"),
            "Mínima mayor que la máxima: CAMARA_RANGO_INVALIDO en el campo mínima, con el nombre");
        var ambiente = await Camara("Depósito seco", 300, "AMBIENTE", 3, 9);
        var seco = await Ok("GET", "camaras/" + ambiente);
        Check(seco["temperaturaMinima"] is null && seco["temperaturaMaxima"] is null, "Una cámara AMBIENTE no guarda rango de temperatura");

        await Ok("PUT", "camaras/" + c1, new { codigo, nombre = "Prueba editada " + sufijo, tipo = "CONGELACION", capacidadKg = 600m, temperaturaMinima = -20m, temperaturaMaxima = -15m });
        ficha = await Ok("GET", "camaras/" + c1);
        Check(ficha["nombre"]!.ToString() == "Prueba editada " + sufijo && ficha["capacidadKg"]!.GetValue<decimal>() == 600 && ficha["tipo"]!.ToString() == "CONGELACION",
            "Edición de nombre, tipo y capacidad");
        var buscada = (await Ok("GET", "camaras?busqueda=" + Uri.EscapeDataString("prueba editada " + sufijo.ToLowerInvariant())))["elementos"]!.AsArray();
        Check(buscada.Count == 1 && Id(buscada[0]!) == c1, "La búsqueda no distingue mayúsculas");

        var llena = await Camara("Cámara llena", 100);
        await Ingresar(llena, 60m);
        var menor = await Call("PUT", "camaras/" + llena, new { codigo = (await Ok("GET", "camaras/" + llena))["codigo"]!.ToString(), nombre = "Cámara llena " + sufijo, tipo = "REFRIGERACION", capacidadKg = 50m, temperaturaMinima = 0m, temperaturaMaxima = 4m });
        Check(menor.Estado == 409 && Codigo(menor.Json) == "CAMARA_CAPACIDAD_MENOR_A_OCUPADO" && Campo(menor.Json) == "capacidadKg" && Mensaje(menor.Json).Contains("60"),
            "No se baja la capacidad por debajo de lo ocupado: dice los kg ocupados");

        await Ok("POST", $"camaras/{c1}/estado", new { activo = false });
        Check(!(await Ok("GET", "camaras/" + c1))["activa"]!.GetValue<bool>(), "Una cámara vacía se desactiva");
        await Ok("POST", $"camaras/{c1}/estado", new { activo = true });
        Check((await Ok("GET", "camaras/" + c1))["activa"]!.GetValue<bool>(), "Y se vuelve a activar");
        var conStock = await Call("POST", $"camaras/{llena}/estado", new { activo = false });
        Check(conStock.Estado == 409 && Codigo(conStock.Json) == "CAMARA_CON_STOCK" && Mensaje(conStock.Json).Contains("60") && Mensaje(conStock.Json).Contains("1 lote"),
            "Con stock no se desactiva: CAMARA_CON_STOCK con los kg y los lotes");
    }

    private static async Task EntradaSinEspacioEInactiva()
    {
        var chica = await Camara("Cámara chica", 80);
        var grande = await Camara("Cámara grande", 1000);
        var lote = await LoteExterno(productoKg);
        var pesaje = Id(await Ok("POST", "pesajes", new { loteId = lote, pesoBruto = 120.5m, tara = 0.5m, unidad = "kg" }));
        var sinEspacio = await Call("POST", "entradas-inventario", new { pesajeId = pesaje, camaraId = chica });
        var texto = Mensaje(sinEspacio.Json);
        Check(sinEspacio.Estado == 409 && Codigo(sinEspacio.Json) == "CAMARA_SIN_ESPACIO" && Campo(sinEspacio.Json) == "camaraId"
              && texto.Contains("Cámara chica " + sufijo) && texto.Contains("80 kg libres") && texto.Contains("120 kg"),
            "Entrada de 120 kg en una cámara con 80 kg libres: CAMARA_SIN_ESPACIO con la cámara y los kg");
        Check(texto.Contains("Cámara grande " + sufijo), "El mensaje sugiere otra cámara con espacio");
        await Ok("POST", "entradas-inventario", new { pesajeId = pesaje, camaraId = grande });
        var existencia = (await Ok("GET", $"existencias?camaraId={grande}&tamanoPagina=100"))["elementos"]!.AsArray().Single()!;
        Check(existencia["camaraId"]!.ToString() == grande && existencia["camaraNombre"]!.ToString() == "Cámara grande " + sufijo
              && existencia["cantidadFisica"]!.GetValue<decimal>() == 120, "En la cámara sugerida entra y las existencias muestran la cámara");

        var apagada = await Camara("Cámara apagada", 500);
        await Ok("POST", $"camaras/{apagada}/estado", new { activo = false });
        var otro = Id(await Ok("POST", "pesajes", new { loteId = await LoteExterno(productoKg), pesoBruto = 10.5m, tara = 0.5m, unidad = "kg" }));
        var inactiva = await Call("POST", "entradas-inventario", new { pesajeId = otro, camaraId = apagada });
        Check(inactiva.Estado == 409 && Codigo(inactiva.Json) == "CAMARA_INACTIVA" && Mensaje(inactiva.Json).Contains("Cámara apagada " + sufijo),
            "Una cámara desactivada no recibe lotes: CAMARA_INACTIVA con su nombre");
    }

    private static async Task RechazoDeUnaCamara()
    {
        var camara1 = await Camara("Cámara fría 1", 1000);
        var camara2 = await Camara("Cámara fría 2", 1000);
        var lote1 = await Ingresar(camara1, 20m);
        var lote2 = await Ingresar(camara2, 30m);
        var ahora = DateTime.UtcNow;
        var control = Id(await Ok("POST", "controles-frio", new
        {
            camaraId = camara1, temperatura = 9m, evaluacion = "RECHAZADO", fecha = ahora,
            inicioFalla = ahora.AddHours(-2), observacion = "Puerta abierta toda la noche"
        }));
        string Estado(JsonNode lista, string lote) => lista["elementos"]!.AsArray().Single(x => x!["loteId"]!.ToString() == lote)!["estado"]!.ToString();
        Check(Estado(await Ok("GET", $"existencias?camaraId={camara1}&tamanoPagina=100"), lote1) == "BLOQUEADO",
            "Rechazar la cámara 1 bloquea su lote");
        Check(Estado(await Ok("GET", $"existencias?camaraId={camara2}&tamanoPagina=100"), lote2) == "APTO",
            "El lote de la cámara 2 sigue apto: se filtra por cámara, no por texto");
        var lecturas = (await Ok("GET", "controles-frio?tamanoPagina=100"))["elementos"]!.AsArray();
        var lectura = lecturas.Single(x => Id(x!) == control)!;
        Check(lectura["fueraDeRango"]!.GetValue<bool>() && lectura["camaraId"]!.ToString() == camara1 && lectura["ubicacion"]!.ToString() == "Cámara fría 1 " + sufijo,
            "La lectura de 9 °C queda marcada fuera del rango de 0 a 4 °C de su cámara");
        var normal = Id(await Ok("POST", "controles-frio", new { camaraId = camara2, temperatura = 3m, evaluacion = "APTO", fecha = DateTime.UtcNow, observacion = "Lectura normal" }));
        lecturas = (await Ok("GET", "controles-frio?tamanoPagina=100"))["elementos"]!.AsArray();
        Check(!lecturas.Single(x => Id(x!) == normal)!["fueraDeRango"]!.GetValue<bool>(), "Una lectura dentro del rango no se marca");
    }

    private static async Task OcupacionYEliminacion()
    {
        var camara = await Camara("Cámara mixta", 100);
        await Ingresar(camara, 10m);
        await Ingresar(camara, 500m, await Producto("g"), "g");
        await Ingresar(camara, 5m, await Producto("unidad", "DERIVADO", "Cabeza de cerdo " + sufijo), "unidad");
        var ocupacion = await Ok("GET", $"camaras/{camara}/ocupacion");
        Check(ocupacion["kgOcupados"]!.GetValue<decimal>() == 10.5m && ocupacion["kgLibres"]!.GetValue<decimal>() == 89.5m,
            "10 kg y 500 g ocupan 10,5 kg: los gramos se dividen entre 1000");
        Check(ocupacion["unidades"]!.GetValue<decimal>() == 5 && ocupacion["cantidadLotes"]!.GetValue<int>() == 3 && ocupacion["porcentaje"]!.GetValue<decimal>() == 10.5m,
            "Las 5 unidades se cuentan aparte y no suman kg; el porcentaje es de la capacidad");
        var fila = (await Ok("GET", "camaras?busqueda=" + Uri.EscapeDataString("camara mixta " + sufijo)))["elementos"]!.AsArray().Single()!;
        Check(fila["kgOcupados"]!.GetValue<decimal>() == 10.5m && fila["unidades"]!.GetValue<decimal>() == 5,
            "El listado (buscando sin tilde) trae la misma ocupación");

        var conStock = await Call("DELETE", $"camaras/{camara}?motivo=Prueba");
        Check(conStock.Estado == 409 && Codigo(conStock.Json) == "CAMARA_CON_STOCK" && Mensaje(conStock.Json).Contains("10,5"),
            "No se elimina una cámara con stock: dice los kg");
        var nueva = await Camara("Cámara nueva", 200);
        Check((await Ok("DELETE", $"camaras/{nueva}?motivo=Creada por error"))["modo"]!.ToString() == "FISICO",
            "Una cámara vacía y sin historial se borra de la base");
        Check((await Call("GET", "camaras/" + nueva)).Estado == 404, "Y ya no existe");
        var usada = await Camara("Cámara usada", 200);
        await Ok("POST", "controles-frio", new { camaraId = usada, temperatura = 2m, evaluacion = "APTO", fecha = DateTime.UtcNow, observacion = "Lectura normal" });
        var logico = await Ok("DELETE", $"camaras/{usada}?motivo=Se dejó de usar");
        Check(logico["modo"]!.ToString() == "LOGICO" && logico["vinculos"]!.AsArray().Any(v => v!.ToString() == "controles de frío"),
            "Una cámara con historial va a la papelera");
        var listado = (await Ok("GET", "camaras?tamanoPagina=100"))["elementos"]!.AsArray();
        Check(!listado.Any(x => Id(x!) == usada), "La cámara eliminada sale del listado");
        var papelera = (await Ok("GET", "papelera?tipo=Camara&tamanoPagina=100"))["elementos"]!.AsArray();
        Check(papelera.Any(x => Id(x!) == usada), "Y aparece en la papelera como Cámara");
    }

    private static object Orden(string tipo, string producto, string unidad = "kg") => new
    {
        tipo, animalId = (string?)null, inicioPrevisto = DateTime.UtcNow, finPrevisto = DateTime.UtcNow.AddHours(6), observacion = "",
        previsiones = new[] { new { productoId = producto, cantidadEstimada = 4m, unidad } }
    };

    /// <summary>S-C · cada rechazo de una previsión dice qué producto falla y por qué, con el campo de su fila.</summary>
    private static async Task OrdenConProductoNombrado()
    {
        var noExiste = await Call("POST", "ordenes-produccion", Orden("FABRICACION", Guid.NewGuid().ToString()));
        Check(noExiste.Estado == 404 && Codigo(noExiste.Json) == "PRODUCTO_NO_ENCONTRADO" && Campo(noExiste.Json) == "Previsiones[0].ProductoId",
            "Producto que no existe: PRODUCTO_NO_ENCONTRADO (404) en Previsiones[0].ProductoId");

        var manteca = await Producto("kg", "DERIVADO", "Manteca " + sufijo);
        await Ok("POST", $"productos/{manteca}/estado", new { activo = false });
        var inactivo = await Call("POST", "ordenes-produccion", Orden("FABRICACION", manteca));
        Check(inactivo.Estado == 409 && Codigo(inactivo.Json) == "PREVISION_PRODUCTO_INACTIVO" && Mensaje(inactivo.Json).Contains("Manteca " + sufijo),
            "Producto inactivo: PREVISION_PRODUCTO_INACTIVO y el mensaje nombra «Manteca»");

        await Ok("POST", $"clasificaciones/{ultimaClasificacion}/estado", new { activo = false });
        var sinClasificacion = await Call("POST", "ordenes-produccion", Orden("FABRICACION", manteca));
        Check(sinClasificacion.Estado == 409 && Codigo(sinClasificacion.Json) == "PREVISION_CLASIFICACION_INACTIVA" &&
            Mensaje(sinClasificacion.Json).Contains("Manteca " + sufijo) && Mensaje(sinClasificacion.Json).Contains("PS" + sufijo),
            "Clasificación inactiva: PREVISION_CLASIFICACION_INACTIVA con el producto y su clasificación");

        var chorizo = await Producto("kg", "DERIVADO", "Chorizo " + sufijo);
        var unidad = await Call("POST", "ordenes-produccion", Orden("FABRICACION", chorizo, "unidad"));
        Check(unidad.Estado == 400 && Codigo(unidad.Json) == "PREVISION_UNIDAD_INCOMPATIBLE" && Campo(unidad.Json) == "Previsiones[0].Unidad" &&
            Mensaje(unidad.Json).Contains("Chorizo " + sufijo) && Mensaje(unidad.Json).Contains("kg"),
            "Unidad distinta: PREVISION_UNIDAD_INCOMPATIBLE dice el producto y la unidad esperada");

        var costilla = await Producto("kg", "CARNE_FRESCA", "Costilla " + sufijo);
        var familia = await Call("POST", "ordenes-produccion", Orden("FABRICACION", costilla));
        Check(familia.Estado == 400 && Codigo(familia.Json) == "PREVISION_FAMILIA_INCOMPATIBLE" &&
            Mensaje(familia.Json).Contains("Costilla " + sufijo) && Mensaje(familia.Json).Contains("derivados"),
            "Carne fresca en una fabricación: PREVISION_FAMILIA_INCOMPATIBLE explica que solo admite derivados");
        await Ok("POST", "ordenes-produccion", Orden("FABRICACION", chorizo));
        Check(true, "Con un derivado en kg la orden de fabricación se crea");
    }

    /// <summary>S-C · el consumo dice el lote, el producto y lo disponible; el resultado incompatible dice el producto.</summary>
    private static async Task ConsumoYResultadoConNombre()
    {
        var grasa = await Producto("kg", "DERIVADO", "Grasa " + sufijo);
        var camara = await Camara("Cámara de insumos", 500);
        await Ingresar(camara, 3m, grasa);
        var fila = (await Ok("GET", $"existencias?camaraId={camara}"))["elementos"]!.AsArray().Single()!;
        var existencia = fila["id"]!.ToString();
        var codigoLote = fila["lote"]!.ToString();
        var chorizo = await Producto("kg", "DERIVADO", "Embutido " + sufijo);
        var orden = Id(await Ok("POST", "ordenes-produccion", Orden("FABRICACION", chorizo)));
        await Ok("POST", $"ordenes-produccion/{orden}/iniciar");
        var demasiado = await Call("POST", $"ordenes-produccion/{orden}/consumos", new { existenciaId = existencia, cantidad = 5m, referenciaUnica = Guid.NewGuid() });
        var texto = Mensaje(demasiado.Json);
        Check(demasiado.Estado == 409 && Codigo(demasiado.Json) == "SIN_EXISTENCIA_DISPONIBLE" && texto.Contains(codigoLote) &&
            texto.Contains("Grasa " + sufijo) && texto.Contains("3 kg") && texto.Contains("5 kg"),
            "Consumo mayor que el stock: el mensaje dice el lote, el producto, 3 kg disponibles y 5 kg pedidos");
        await Ok("POST", $"ordenes-produccion/{orden}/consumos", new { existenciaId = existencia, cantidad = 2m, referenciaUnica = Guid.NewGuid() });
        var costilla = await Producto("kg", "CARNE_FRESCA", "Lomo " + sufijo);
        var resultado = await Call("POST", $"ordenes-produccion/{orden}/confirmar", new
        {
            resultados = new[] { new { productoId = costilla, codigoLote = "LS-R" + sufijo, vencimiento = DateTime.UtcNow.AddDays(20) } }
        });
        Check(resultado.Estado == 400 && Codigo(resultado.Json) == "PRODUCTO_INCOMPATIBLE" && Mensaje(resultado.Json).Contains("Lomo " + sufijo),
            "Resultado de otra familia: PRODUCTO_INCOMPATIBLE nombra el producto");
    }

    /// <summary>Producto propio de estas pruebas (con su clasificación), para no tocar el catálogo que usan los demás módulos.</summary>
    private static async Task<string> Producto(string unidad, string familia = "CARNE_FRESCA", string? nombre = null)
    {
        var codigo = $"PS{sufijo}{++productos:00}";
        var clasificacion = ultimaClasificacion = Id(await Ok("POST", "clasificaciones", new { codigo, nombre = "Prueba S " + codigo, familia, descripcion = "" }));
        return Id(await Ok("POST", "productos", new { codigo, nombre = nombre ?? "Prueba S " + codigo, presentacion = "Prueba", unidadVenta = unidad, descripcion = "", clasificacionProductoId = clasificacion }));
    }

    /// <summary>Lote externo del producto, pesado con tara 0,5 y entrado en la cámara. Devuelve el id del lote.</summary>
    private static async Task<string> Ingresar(string camara, decimal neto, string? producto = null, string unidad = "kg")
    {
        var lote = await LoteExterno(producto ?? productoKg);
        // Un lote por unidad se pesa con su cantidad entera (S-A).
        var pesaje = Id(await Ok("POST", "pesajes", unidad == "unidad"
            ? new { loteId = lote, pesoBruto = (decimal?)null, tara = (decimal?)null, unidad, cantidad = (decimal?)neto }
            : new { loteId = lote, pesoBruto = (decimal?)neto + 0.5m, tara = (decimal?)0.5m, unidad, cantidad = (decimal?)null }));
        await Ok("POST", "entradas-inventario", new { pesajeId = pesaje, camaraId = camara });
        return lote;
    }

    private static async Task<string> LoteExterno(string producto) => Id(await Ok("POST", "lotes/externos", new
    {
        productoId = producto, codigo = "LS-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(), referencia = "GUIA-S" + sufijo,
        procedencia = "Proveedor de prueba", fechaProduccion = DateTime.UtcNow.AddDays(-1), vencimiento = DateTime.UtcNow.AddDays(10)
    }));
}
