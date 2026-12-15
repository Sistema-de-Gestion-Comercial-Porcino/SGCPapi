using System.Net.Http.Json;
using System.Text.Json.Nodes;
using SGCP.Api.Comun;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Servicios;

public static class ErroresYTablero
{
    public static async Task Ejecutar(HttpClient http)
    {
        var original = http.DefaultRequestHeaders.Authorization;
        int numero = 0;
        void Check(bool bien, string nombre)
        {
            if (!bien) throw new Exception("FALLÓ Victor: " + nombre);
            Console.WriteLine($"OK Victor {++numero} · {nombre}");
        }
        async Task<(int Estado, JsonNode? Json)> Call(string metodo, string ruta, object? cuerpo = null)
        {
            // La suite completa también incluye los perfiles de eliminación: respetar la
            // ventana real de acceso sin aumentar ni desactivar el límite de producción.
            for (var intento = 0; ; intento++)
            {
            using var req = new HttpRequestMessage(new HttpMethod(metodo), ruta);
            if (cuerpo is not null) req.Content = JsonContent.Create(cuerpo);
            using var res = await http.SendAsync(req);
            var text = await res.Content.ReadAsStringAsync();
            if ((int)res.StatusCode == 429 && ruta.StartsWith("auth/", StringComparison.Ordinal) && intento < 13)
            {
                await Task.Delay(TimeSpan.FromSeconds(5));
                continue;
            }
            if ((int)res.StatusCode >= 500) throw new Exception($"Victor {metodo} {ruta}: {text}");
            return ((int)res.StatusCode, string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text));
            }
        }
        async Task<JsonNode> Ok(string metodo, string ruta, object? cuerpo = null)
        {
            var r = await Call(metodo, ruta, cuerpo);
            if (r.Estado >= 300) throw new Exception($"Victor {metodo} {ruta}: {r.Estado} {r.Json}");
            return r.Json ?? new JsonObject();
        }
        async Task Error(string ruta, object cuerpo, int estado, string campo, string? contiene = null)
        {
            var r = await Call("POST", ruta, cuerpo);
            Check(r.Estado == estado && r.Json?["detalles"] is JsonArray d && d.Any(x => x?["campo"]?.ToString() == campo)
                && (contiene is null || r.Json["mensaje"]!.ToString().Contains(contiene)), $"{ruta}: {estado}, campo {campo} y registro identificable");
        }
        decimal Valor(JsonNode j, string bloque, string propiedad) => j[bloque]![propiedad]!.GetValue<decimal>();
        try
        {
            http.DefaultRequestHeaders.Authorization = null;
            Check((await Call("GET", "tablero")).Estado == 401, "El tablero exige sesión");
            var desconocida = await Call("POST", "auth/login", new { login = "no.existe.victor", clave = "Incorrecta-2026!" });
            var incorrecta = await Call("POST", "auth/login", new { login = "admin", clave = "Incorrecta-2026!" });
            Check(desconocida.Estado == 401 && incorrecta.Estado == 401 && desconocida.Json!["mensaje"]!.ToString() == "Usuario o contraseña incorrectos."
                && desconocida.Json["mensaje"]!.ToString() == incorrecta.Json!["mensaje"]!.ToString(), "El inicio de sesión no revela si existe la cuenta");
            var acceso = await Ok("POST", "auth/login", new { login = "admin", clave = "Prueba-local-2026!" });
            http.DefaultRequestHeaders.Authorization = new("Bearer", acceso["token"]!.ToString());
            var secretoInvalido = "NoRevelar9";
            var validacionSecreta = await Call("POST", "auth/registro-comprador", new { nombre = "Validación", login = "vic.secreto", correo = "correo-invalido", clave = secretoInvalido, telefono = "70000000" });
            Check(validacionSecreta.Estado == 400 && !validacionSecreta.Json!.ToJsonString().Contains(secretoInvalido),
                "Los detalles de validación nunca devuelven la contraseña enviada");
            var bad = await Call("GET", "tablero?desde=2026-12-12&hasta=2026-12-11");
            Check(bad.Estado == 400 && bad.Json!["detalles"]![0]!["campo"]!.ToString() == "Hasta", "Un intervalo invertido identifica Hasta");
            Check((await Call("GET", "tablero?hasta=0001-01-01")).Estado == 400, "Una fecha extrema no produce un error interno");
            await Error("clientes", new { nombre = "", tipo = "Consumidor final", telefono = "70000000", direccion = "", identificacionFiscal = "", condicionHabitual = "CONTADO", observaciones = "" }, 400, "Nombre");
            var clasificacion = (await Ok("POST", "clasificaciones", new { codigo = "VICERRCLS", nombre = "Clasificación Victor", familia = "CARNE_FRESCA", descripcion = "Prueba aislada" }))["id"]!.ToString();
            await Error("clasificaciones", new { codigo = "VICERRCLS", nombre = "Clasificación duplicada", familia = "CARNE_FRESCA", descripcion = "" }, 409, "Codigo", "VICERRCLS");
            var producto = (await Ok("POST", "productos", new { codigo = "VICERRPRD", nombre = "Producto Victor", presentacion = "Prueba", unidadVenta = "kg", descripcion = "", clasificacionProductoId = clasificacion }))["id"]!.ToString();
            await Error("productos", new { codigo = "VICERRPRD", nombre = "Producto duplicado", presentacion = "Prueba", unidadVenta = "kg", descripcion = "", clasificacionProductoId = clasificacion }, 409, "Codigo", "VICERRPRD");
            await Error($"productos/{producto}/precios", new { costoReferencia = 20, precioVenta = 10, vigenteDesde = DateTime.UtcNow.AddMinutes(-1) }, 409, "ConfirmarMargenNoPositivo");
            await Ok("POST", $"productos/{producto}/precios", new { costoReferencia = 10, precioVenta = 20, vigenteDesde = DateTime.UtcNow.AddDays(-3) });
            var inexistente = Guid.NewGuid();
            foreach (var ruta in new[] { $"clasificaciones/{inexistente}", $"clientes/{inexistente}", $"productos/{inexistente}", $"usuarios/{inexistente}", $"pedidos/{inexistente}", $"ordenes-produccion/{inexistente}" })
            {
                var ausente = await Call("GET", ruta);
                Check(ausente.Estado == 404 && ausente.Json?["detalles"] is JsonArray dl && dl.Count > 0 && dl[0]?["campo"] is not null,
                    ruta.Split('/')[0] + ": un registro ausente conserva 404 y un detalle estructurado");
            }
            var reporteError = await Call("GET", "reportes/CLIENTES?estado=DESCONOCIDO");
            Check(reporteError.Estado == 400 && reporteError.Json!["detalles"]![0]!["campo"]!.ToString() == "Estado", "Un filtro inválido del reporte identifica Estado");
            var transporte = new { codigo = "VIC-TRANSP", modalidad = "PROPIO", transportista = "Transporte Victor", contacto = "70000000", placa = "PRUEBA", descripcionVehiculo = "Datos sintéticos", conservacion = "Condiciones de prueba" };
            var transporteId = (await Ok("POST", "transportes", transporte))["id"]!.ToString();
            await Error("transportes", transporte, 409, "Codigo", "VIC-TRANSP");
            await Error("lotes/externos", new { productoId = producto, codigo = "VIC-VENCIDO", referencia = "Prueba", procedencia = "Prueba aislada", fechaProduccion = DateTime.UtcNow.AddDays(-3), vencimiento = DateTime.UtcNow.AddDays(-1) }, 409, "Vencimiento", "VICERRPRD");
            var cliente = (await Ok("POST", "clientes", new { nombre = "Cliente Victor tablero", tipo = "Consumidor final", telefono = "70000000", direccion = "Prueba", identificacionFiscal = "", condicionHabitual = "CONTADO", observaciones = "" }))["id"]!.ToString();
            await Error("cotizaciones", new { clienteId = cliente, canal = "LOCAL", vigenteHasta = DateTime.UtcNow.AddDays(-1), detalles = new[] { new { productoId = producto, cantidad = 10, unidad = "kg", precioUnitario = 20 } } }, 400, "VigenteHasta");
            var cotizacion = (await Ok("POST", "cotizaciones", new { clienteId = cliente, canal = "LOCAL", vigenteHasta = DateTime.UtcNow.AddDays(2), detalles = new[] { new { productoId = producto, cantidad = 10, unidad = "kg", precioUnitario = 20 } } }))["id"]!.ToString();
            await Ok("POST", $"cotizaciones/{cotizacion}/presentar");
            await Ok("POST", $"cotizaciones/{cotizacion}/aceptar");
            var baseTablero = await Ok("GET", "tablero");
            var pedido = (await Ok("POST", "pedidos", new { cotizacionId = cotizacion, fechaComprometida = DateTime.UtcNow.AddDays(1), condicionPago = "CONTADO" }))["id"]!.ToString();
            var cargos = (await Ok("GET", $"cargos?pedidoId={pedido}"))["elementos"]!.AsArray();
            var cargo = cargos.Single()!["id"]!.ToString();
            await Error("pagos", new { clienteId = cliente, referenciaUnica = "VIC-SOBREPAGO", importe = 250, fecha = DateTime.UtcNow, medio = "Efectivo", aplicaciones = new[] { new { cargoId = cargo, importe = 250 } } }, 409, "Aplicaciones[0].Importe", "200");
            var pago = (await Ok("POST", "pagos", new { clienteId = cliente, referenciaUnica = "VIC-EFECTIVO", importe = 100, fecha = DateTime.UtcNow, medio = "Efectivo", aplicaciones = new[] { new { cargoId = cargo, importe = 100 } } }))["id"]!.ToString();
            var sena = (await Ok("POST", "senas", new { pedidoId = pedido, referenciaUnica = "VIC-QR", importe = 50, fecha = DateTime.UtcNow, medio = "QR" }))["id"]!.ToString();
            var actual = await Ok("GET", "tablero");
            Check(Valor(actual, "cobrado", "hoy") - Valor(baseTablero, "cobrado", "hoy") == 150, "Cobrado suma el pago de 100 y la seña de 50 una sola vez");
            Check(Valor(actual, "vendido", "hoy") - Valor(baseTablero, "vendido", "hoy") == 200, "Vendido suma los cargos del pedido, no la cotización");
            Check(Valor(actual, "porCobrar", "total") - Valor(baseTablero, "porCobrar", "total") == 100, "Por cobrar descuenta únicamente los pagos aplicados");
            Check(Valor(actual, "senas", "hoy") - Valor(baseTablero, "senas", "hoy") == 50, "La seña aparece como detalle de Cobrado");
            await Ok("POST", $"senas/{sena}/aplicar", new { cargoId = cargo });
            var aplicada = await Ok("GET", "tablero");
            Check(Valor(aplicada, "cobrado", "hoy") == Valor(actual, "cobrado", "hoy") && Valor(aplicada, "porCobrar", "total") == Valor(actual, "porCobrar", "total") - 50,
                "Aplicar una seña no vuelve a cobrarla y sí reduce la deuda");
            await Ok("POST", $"pagos/{pago}/anular", new { motivo = "Corrección en prueba aislada" });
            var anulado = await Ok("GET", "tablero");
            Check(Valor(anulado, "cobrado", "hoy") == Valor(aplicada, "cobrado", "hoy") - 100, "El tablero excluye pagos anulados");
            var fechaTarde = HoraBolivia.InicioUtc(HoraBolivia.Dia(DateTime.UtcNow)).AddMinutes(-30);
            var antesTarde = await Ok("GET", "tablero");
            await Ok("POST", "pagos", new { clienteId = cliente, referenciaUnica = "VIC-2330", importe = 25, fecha = fechaTarde, medio = "Transferencia", aplicaciones = new[] { new { cargoId = cargo, importe = 25 } } });
            var despuesTarde = await Ok("GET", "tablero");
            var ayer = HoraBolivia.Dia(fechaTarde).ToString("yyyy-MM-dd");
            decimal DelDia(JsonNode j) => j["serie"]!.AsArray().Single(x => x!["fecha"]!.ToString() == ayer)!["cobrado"]!.GetValue<decimal>();
            Check(Valor(despuesTarde, "cobrado", "hoy") == Valor(antesTarde, "cobrado", "hoy") && DelDia(despuesTarde) - DelDia(antesTarde) == 25,
                "HTTP: un pago de ayer a las 23:30 se suma a ayer, no a hoy");
            var inventarioAntes = await Ok("GET", "tablero");
            async Task<(string Lote, string Existencia)> Entrada(string productoId, string codigo, string unidad, decimal cantidad)
            {
                var lote = (await Ok("POST", "lotes/externos", new { productoId, codigo, referencia = codigo, procedencia = "Prueba aislada", fechaProduccion = DateTime.UtcNow.AddDays(-1), vencimiento = DateTime.UtcNow.AddDays(2) }))["id"]!.ToString();
                var pesaje = (await Ok("POST", "pesajes", unidad == "unidad"
                    ? new { loteId = lote, cantidad, unidad, observacion = "Prueba aislada" }
                    : (object)new { loteId = lote, pesoBruto = cantidad, tara = 0, unidad, observacion = "Prueba aislada" }))["id"]!.ToString();
                await Ok("POST", "entradas-inventario", new { pesajeId = pesaje, camaraId = await CamarasDePrueba.Id(http, "Cámara de verificación Victor") });
                var existencias = (await Ok("GET", $"existencias?productoId={productoId}"))["elementos"]!.AsArray();
                return (lote, existencias.Single(x => x!["loteId"]!.ToString() == lote)!["id"]!.ToString());
            }
            var principal = await Entrada(producto, "VIC-LOTE-KG", "kg", 20);
            async Task<string> ProductoUnidad(string codigo, string unidadVenta) => (await Ok("POST", "productos", new { codigo, nombre = codigo, presentacion = "Prueba", unidadVenta, descripcion = "", clasificacionProductoId = clasificacion }))["id"]!.ToString();
            var productoGramos = await ProductoUnidad("VIC-GRAMOS", "g");
            var gramos = await Entrada(productoGramos, "VIC-LOTE-G", "g", 500);
            var productoUnidades = await ProductoUnidad("VIC-UNIDADES", "unidad");
            await Entrada(productoUnidades, "VIC-LOTE-UN", "unidad", 5);
            var detalle = (await Ok("GET", $"pedidos/{pedido}"))["detalles"]!.AsArray().Single()!["id"]!.ToString();
            await Ok("POST", "reservas", new { detallePedidoId = detalle, existenciaId = principal.Existencia, cantidad = 10 });
            var inventarioActual = await Ok("GET", "tablero");
            Check(Valor(inventarioActual, "inventario", "kgDisponibles") - Valor(inventarioAntes, "inventario", "kgDisponibles") == 10.5m
                && Valor(inventarioActual, "inventario", "unidadesDisponibles") - Valor(inventarioAntes, "inventario", "unidadesDisponibles") == 5,
                "Inventario: 500 g son 0,5 kg, las unidades se separan y las reservas se descuentan");
            Check(inventarioActual["alertas"]!.AsArray().Any(x => x!["tipo"]!.ToString() == "LOTE_POR_VENCER" && x["titulo"]!.ToString().Contains("VIC-LOTE-KG")),
                "El tablero alerta con el código real de un lote próximo a vencer");
            await Ok("POST", $"lotes/{gramos.Lote}/rechazar", new { motivo = "Bloqueo en prueba aislada" });
            var bloqueado = await Ok("GET", "tablero");
            Check(Valor(bloqueado, "inventario", "kgDisponibles") == Valor(inventarioActual, "inventario", "kgDisponibles") - 0.5m,
                "Un lote bloqueado deja de sumar stock disponible");
            var rolEntrega = (await Ok("GET", "roles")).AsArray().Single(x => x!["nombre"]!.ToString() == "ENTREGA")!["id"]!.ToString();
            var responsable = (await Ok("POST", "usuarios", new { nombre = "Repartidor Victor", login = "vic.entrega", correo = "vic.entrega@prueba.local", telefono = "70000000", clave = "Prueba-Victor-2026!", roles = new[] { rolEntrega } }))["id"]!.ToString();
            var rutaEntrega = (await Ok("POST", "rutas", new { transporteId, responsableId = responsable, fecha = DateTime.UtcNow, zona = "Prueba aislada" }))["id"]!.ToString();
            var entrega = (await Ok("POST", "entregas", new { pedidoId = pedido, rutaId = rutaEntrega, responsableId = responsable, modalidad = "DOMICILIO", fechaPrevista = DateTime.UtcNow }))["id"]!.ToString();
            var preparada = await Ok("GET", "tablero");
            Check(preparada["entregasPorRepartidor"]!.AsArray().Any(x => x!["nombre"]!.ToString() == "Repartidor Victor" && x["pendientes"]!.GetValue<int>() == 1),
                "Las entregas preparadas aparecen en el bloque de su repartidor");
            var saldoActual = (await Ok("GET", $"saldos?pedidoId={pedido}"))["total"]!.GetValue<decimal>();
            await Ok("POST", $"pedidos/{pedido}/condiciones-pago", new { modalidad = "CREDITO_ACORDADO", importeAutorizado = saldoActual, vencimiento = DateTime.UtcNow.AddDays(2) });
            await Ok("POST", $"entregas/{entrega}/despachar");
            var versionEntrega = (await Ok("GET", $"pedidos/{pedido}"))["versionEntrega"]!.GetValue<int>();
            await Ok("POST", $"entregas/{entrega}/resolucion", new { tipo = "DESCONTAR", importe = 25, cargoId = (string?)null, motivo = "Descuento acordado de prueba", versionActual = versionEntrega });
            var descontado = await Ok("GET", "tablero");
            Check(Valor(descontado, "porCobrar", "total") == Valor(preparada, "porCobrar", "total") - 25,
                "Un ajuste negativo por resolución reduce el saldo del tablero");
            Check(descontado["entregasPorRepartidor"]!.AsArray().Any(x => x!["nombre"]!.ToString() == "Repartidor Victor" && x["entregadas"]!.GetValue<int>() == 1),
                "Una entrega resuelta actualiza el gráfico de repartidores");
            var rango = await Ok("GET", "tablero?desde=2026-01-01&hasta=2026-01-03");
            Check(rango["serie"]!.AsArray().Count == 3 && rango["serie"]!.AsArray().All(x => x!["cobrado"]!.GetValue<decimal>() == 0), "La serie incluye días sin movimiento con cero");
            var roles = (await Ok("GET", "roles")).AsArray();
            var sesionesPerfiles = new Dictionary<string, string>();
            foreach (var perfil in new[] { "ALMACEN", "ADMINISTRADOR", "FINANZAS", "PROPIETARIO" })
            {
                var rol = roles.Single(x => x!["nombre"]!.ToString() == perfil)!["id"]!.ToString();
                var login = "vic." + perfil.ToLowerInvariant();
                await Ok("POST", "usuarios", new { nombre = "Prueba " + perfil, login, correo = login + "@prueba.local", telefono = "70000000", clave = "Prueba-Victor-2026!", roles = new[] { rol } });
                if (perfil == "ALMACEN") await Error("usuarios", new { nombre = "Correo duplicado", login = "vic.otro.correo", correo = login + "@prueba.local", telefono = "70000000", clave = "Prueba-Victor-2026!", roles = new[] { rol } }, 409, "Correo", login + "@prueba.local");
                var sesion = await Ok("POST", "auth/login", new { login, clave = "Prueba-Victor-2026!" });
                sesionesPerfiles[login] = sesion["token"]!.ToString();
                http.DefaultRequestHeaders.Authorization = new("Bearer", sesion["token"]!.ToString());
                var vista = await Ok("GET", "tablero");
                Check(perfil == "PROPIETARIO" ? vista["cobrado"] is not null && vista["inventario"] is not null
                    : perfil == "FINANZAS" ? vista["cobrado"] is not null && vista["inventario"] is null
                    : vista["cobrado"] is null && vista["porCobrar"] is null && vista["inventario"] is not null,
                    $"{perfil}: la API devuelve solo sus bloques autorizados");
                http.DefaultRequestHeaders.Authorization = new("Bearer", acceso["token"]!.ToString());
            }
            await Ok("POST", "auth/registro-comprador", new { nombre = "Comprador Victor", login = "vic.comprador", correo = "vic.comprador@prueba.local", clave = "Prueba-Victor-2026!", telefono = "70000000" });
            var comprador = await Ok("POST", "auth/login", new { login = "vic.comprador", clave = "Prueba-Victor-2026!" });
            sesionesPerfiles["vic.comprador"] = comprador["token"]!.ToString();
            http.DefaultRequestHeaders.Authorization = new("Bearer", acceso["token"]!.ToString());
            // D-B · La entrega quedó ENTREGADA: emitir, consultar, PDF, anular y volver a emitir.
            var nota = await Ok("POST", $"pedidos/{pedido}/nota-venta");
            var notaId = nota["id"]!.ToString();
            var numeroNota = nota["numero"]!.GetValue<int>();
            Check(nota["codigo"]!.ToString() == $"NV-{numeroNota:000000}" && nota["total"]!.GetValue<decimal>() > 0,
                "La nota emitida recibe correlativo NV y total de cargos entregados");
            var notaConsultada = await Ok("GET", $"notas-venta/{notaId}");
            Check(notaConsultada["lineas"] is JsonArray lineasNota && lineasNota.Count > 0,
                "La consulta conserva las líneas comerciales de la nota");
            using (var pdfNota = await http.GetAsync($"notas-venta/{notaId}/pdf"))
                Check(pdfNota.IsSuccessStatusCode && pdfNota.Content.Headers.ContentType?.MediaType == "application/pdf"
                    && (await pdfNota.Content.ReadAsByteArrayAsync()).Length > 500,
                    "La nota genera un PDF descargable");
            var repetida = await Call("POST", $"pedidos/{pedido}/nota-venta");
            Check(repetida.Estado == 409 && repetida.Json?["codigo"]?.ToString() == "NOTA_YA_EMITIDA",
                "No se permite emitir dos notas vigentes para el mismo pedido");
            http.DefaultRequestHeaders.Authorization = new("Bearer", sesionesPerfiles["vic.comprador"]);
            using (var pdfAjeno = await http.GetAsync($"notas-venta/{notaId}/pdf"))
                Check((int)pdfAjeno.StatusCode == 403, "El PDF de una nota ajena respeta permisos del comprador");
            http.DefaultRequestHeaders.Authorization = new("Bearer", acceso["token"]!.ToString());
            var anulacion = await Call("POST", $"notas-venta/{notaId}/anular", new { motivo = "Prueba de anulación comercial" });
            Check(anulacion.Estado == 204, "La nota se anula conservando el motivo");
            var notaAnulada = await Ok("GET", $"notas-venta/{notaId}");
            Check(notaAnulada["anulada"]!.GetValue<bool>() && notaAnulada["motivoAnulacion"]!.ToString() == "Prueba de anulación comercial",
                "La consulta identifica la nota anulada y su motivo");
            var nuevaNota = await Ok("POST", $"pedidos/{pedido}/nota-venta");
            Check(nuevaNota["numero"]!.GetValue<int>() == numeroNota + 1,
                "Una nueva emisión después de anular conserva el correlativo histórico");
            http.DefaultRequestHeaders.Authorization = new("Bearer", comprador["token"]!.ToString());
            Check((await Call("GET", "tablero")).Estado == 403 && (await Call("GET", "resumen")).Estado == 200, "El comprador conserva su resumen y no accede al tablero interno");
            var tarde = new DateTime(2026, 12, 12, 3, 30, 0, DateTimeKind.Utc);
            var ventana = HoraBolivia.RangoUtc(new DateOnly(2026, 12, 11), new DateOnly(2026, 12, 11));
            Check(HoraBolivia.Dia(tarde) == new DateOnly(2026, 12, 11) && tarde >= ventana.Desde && tarde < ventana.Hasta,
                "Las 23:30 de Bolivia pertenecen a ese día y no al siguiente UTC");
            Check(ServicioTablero.EstadoPedido(EstadoComercial.CANCELADO, EstadoPreparacion.PREPARADO, EstadoEntrega.ENTREGADA) == "CANCELADO"
                && ServicioTablero.EstadoPedido(EstadoComercial.CONFIRMADO, EstadoPreparacion.PREPARADO, EstadoEntrega.ENTREGADA) == "ENTREGADO",
                "Los estados del tablero respetan cancelación y entrega real");
            Check(ServicioTablero.Medio(" qr ") == "QR" && ServicioTablero.Medio("cheque") == "Otro", "Medios conocidos y medios libres se agrupan sin perder importes");
            try
            {
                new SGCP.Api.Patrones.Comercial.PedidoBuilder().ConCodigo("VIC-BUILDER").AgregarDetalle(Guid.NewGuid(), 1, "kg", 20, 0);
                Check(false, "Un detalle sin costo debe rechazarse");
            }
            catch (ReglaException e)
            {
                Check(e.Codigo == "DETALLE_INVALIDO" && e.Estado == 400 && e.Detalles.OfType<DetalleError>().Any(x => x.Campo == "CostoReferencia"),
                    "El detalle inválido señala CostoReferencia cuando falla el costo, no Cantidad");
            }
            try
            {
                new SGCP.Api.Patrones.Comercial.CondicionCredito().Validar(new SGCP.Api.Dominio.Entidades.CondicionPago
                    { Vencimiento = DateTime.UtcNow.AddDays(-1), ImporteAutorizado = 100 }, 50);
                Check(false, "Un crédito vencido debe rechazarse");
            }
            catch (ReglaException e)
            {
                Check(e.Codigo == "CREDITO_NO_AUTORIZADO" && e.Estado == 409 && e.Detalles.OfType<DetalleError>().Any(x => x.Campo == "Vencimiento"),
                    "El crédito vencido señala Vencimiento sin cambiar su regla ni su código");
            }
            http.DefaultRequestHeaders.Authorization = new("Bearer", acceso["token"]!.ToString());
            await DevolucionesSenas.Ejecutar(http, producto, cliente, sena, sesionesPerfiles);
            await AlertasCamarasVerificacion.Ejecutar(http, producto, productoGramos, productoUnidades, sesionesPerfiles);
            Console.WriteLine($"RESULTADO Victor: {numero} comprobaciones de errores y tablero correctas.");
        }
        finally { http.DefaultRequestHeaders.Authorization = original; }
    }
}
