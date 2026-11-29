using PdfSharp.Pdf.IO;
using SGCP.Api.Patrones.Reportes;
using SGCP.Api.Servicios;

/// <summary>Pruebas sin servidor ni base de datos del documento generado, incluida paginación extrema.</summary>
public static class ReportesPdf
{
    public static void Verificar(string directorio)
    {
        if (directorio == "--pdf-reportes") throw new ArgumentException("Indica una carpeta de salida para los PDF de prueba.");
        Directory.CreateDirectory(directorio);
        var exportador = new ExportadorReportes();
        var clientes = new TablaReporte("Clientes", ["Documento (CI/NIT)", "Nombre", "Tipo", "Teléfono", "Activo"],
        [
            ["Sin registrar", "Cliente de prueba Álvarez", "Consumidor final", "70000001", true],
            ["Sin registrar", "Cliente de prueba Muñoz", "Consumidor final", "70000002", true],
            ["Sin registrar", "Cliente de prueba Roca", "Consumidor final", "70000003", false]
        ]);
        var filtros = new[] { "Periodo: sin límite de fechas", "Cliente: todos", "Estado: todos" };
        var archivos = 0;
        void Revisar(TablaReporte tabla, TipoReporte tipo, string nombre, bool vertical, bool varias = false)
        {
            var columnas = tabla.Columnas.ToArray();
            var filas = tabla.Filas.Select(f => f.ToArray()).ToArray();
            var contenido = exportador.PdfReporte(tabla, tipo, filtros);
            using var pdf = PdfReader.Open(new MemoryStream(contenido), PdfDocumentOpenMode.Import);
            if (pdf.PageCount < 1 || varias && pdf.PageCount < 2) throw new Exception("Paginación incorrecta: " + nombre);
            foreach (var pagina in pdf.Pages)
                if ((pagina.Width.Point < pagina.Height.Point) != vertical) throw new Exception("Orientación incorrecta: " + nombre);
            if (!tabla.Columnas.SequenceEqual(columnas) || !tabla.Filas.SelectMany(f => f).SequenceEqual(filas.SelectMany(f => f)))
                throw new Exception("El diseño modificó la tabla de origen.");
            File.WriteAllBytes(Path.Combine(directorio, nombre + ".pdf"), contenido);
            Console.WriteLine($"OK PDF · {nombre}: {pdf.PageCount} página(s), orientación y datos conservados.");
            archivos++;
        }
        Revisar(clientes, TipoReporte.CLIENTES, "Clientes", false);
        Revisar(clientes with { Filas = [] }, TipoReporte.CLIENTES, "Clientes_sin_resultados", false);
        var muchasFilas = Enumerable.Range(1, 180).Select(i => new object?[]
            { "CI-PRUEBA-" + i, $"Cliente de prueba {i:000} con nombre completo y apellido", "Consumidor final", "70000000", i % 3 != 0 }).ToList();
        Revisar(clientes with { Filas = muchasFilas }, TipoReporte.CLIENTES, "Clientes_multipagina", false, true);
        Revisar(clientes with { Filas = [["CI-LARGO", string.Join(" ", Enumerable.Repeat("Texto extenso sin pérdida", 1000)), "Empresa", "70000000", true]] },
            TipoReporte.CLIENTES, "Cliente_fila_extensa", false, true);
        var pedidos = new TablaReporte("Pedidos", ["Código", "Fecha UTC", "Cliente", "Estado comercial", "Preparación", "Total Bs", "Costo histórico Bs", "Margen histórico Bs"],
            [["PED-PRUEBA-001", new DateTime(2026, 11, 29, 16, 30, 0, DateTimeKind.Utc), "Cliente de prueba", "CONFIRMADO", "PENDIENTE", 70.50m, 50m, 20.50m]]);
        Revisar(pedidos, TipoReporte.PEDIDOS, "Pedidos", false);
        // El renderizador de constancias y las evidencias no pasan por el nuevo diseño de reportes.
        var legado = exportador.Pdf(new TablaReporte("Constancia de entrega", ["Dato", "Valor"], [["Pedido", "PED-PRUEBA-001"]]));
        using (var pdf = PdfReader.Open(new MemoryStream(legado), PdfDocumentOpenMode.Import))
            if (pdf.PageCount != 1) throw new Exception("Se alteró la exportación de constancias.");
        Console.WriteLine($"RESULTADO PDF: {archivos} documentos de prueba y constancia compatibles.");
    }
}
