using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.Data.MySqlClient;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Entidades;
using SGCP.Api.Dominio.Enumeraciones;

public static class MigracionHistorica
{
    public static async Task Verificar(string conexion)
    {
        var cadena = new MySqlConnectionStringBuilder(conexion)
        {
            Database = "sgcp_pruebas_upgrade_" + Guid.NewGuid().ToString("N")
        }.ConnectionString;
        if (!System.Text.RegularExpressions.Regex.IsMatch(new MySqlConnectionStringBuilder(cadena).Database, "^sgcp_pruebas_upgrade_[a-f0-9]{32}$"))
            throw new InvalidOperationException("La migración histórica solo puede usar una base temporal de pruebas.");
        await using var db = new SgcpContext(new DbContextOptionsBuilder<SgcpContext>().UseMySQL(cadena).Options);
        try
        {
            await db.GetService<IMigrator>().MigrateAsync("20261106130825_InicialSprint1");
            var clasificacion = new ClasificacionProducto { Codigo = "H-CLS", Nombre = "Corte histórico", Familia = TipoProducto.CARNE_FRESCA };
            var producto = new Producto
            {
                Codigo = "H-PROD",
                Nombre = "Producto histórico",
                UnidadVenta = "kg",
                Presentacion = "Pieza",
                ClasificacionProductoId = clasificacion.Id,
                FechaAlta = DateTime.UtcNow
            };
            var cliente = new Cliente { Nombre = "Cliente histórico", FechaAlta = DateTime.UtcNow };
            var cotizacion = new Cotizacion
            {
                Codigo = "H-COT",
                ClienteId = cliente.Id,
                Estado = EstadoCotizacion.ACEPTADA,
                Fecha = DateTime.UtcNow,
                VigenteHasta = DateTime.UtcNow.AddDays(1)
            };
            var pedido = new Pedido
            {
                Codigo = "H-PED",
                ClienteId = cliente.Id,
                CotizacionId = cotizacion.Id,
                Fecha = DateTime.UtcNow,
                FechaComprometida = DateTime.UtcNow.AddDays(1),
                CostoEstimadoConfirmado = 60,
                MargenEstimadoConfirmado = 20.50m,
                Detalles = [new DetallePedido
                {
                    ProductoId = producto.Id, CantidadSolicitada = 2, CantidadConfirmada = 2,
                    Unidad = "kg", PrecioAcordado = 40.25m, CostoReferenciaAcordado = 30
                }]
            };
            // Se inserta con el contrato del esquema histórico: TipoDocumento todavía no existe.
            await using var historico = new ContextoSprint1(new DbContextOptionsBuilder<SgcpContext>().UseMySQL(cadena).Options);
            await historico.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO Clientes (Id,Nombre,Tipo,Telefono,Direccion,IdentificacionFiscal,CondicionHabitual,Activo,FechaAlta,Observaciones) VALUES ({cliente.Id},{cliente.Nombre},{cliente.Tipo},{cliente.Telefono},{cliente.Direccion},{cliente.IdentificacionFiscal},{cliente.CondicionHabitual.ToString()},{cliente.Activo},{cliente.FechaAlta},{cliente.Observaciones})");
            historico.AddRange(clasificacion, producto, cotizacion, pedido);
            await historico.SaveChangesAsync();
            db.ChangeTracker.Clear();
            await db.GetService<IMigrator>().MigrateAsync("20261201125112_ResolucionComercialEntrega");
            var usuario = new Usuario { Nombre = "Usuario histórico", Login = "historico", Correo = "historico@prueba.local", HashClave = "Cuenta sintética sin acceso", CreadoEn = DateTime.UtcNow };
            var pago = new Pago { ClienteId = cliente.Id, ReferenciaUnica = "H-SENA", Importe = 25, Fecha = DateTime.UtcNow.AddDays(-1), Medio = "QR", Tipo = TipoPago.SENA, ResponsableId = usuario.Id };
            historico.AddRange(usuario, pago);
            await historico.SaveChangesAsync();
            var senaId = Guid.NewGuid();
            var acuerdo = "Acuerdo histórico: no inferir una devolución de este texto";
            var resueltaEn = DateTime.UtcNow;
            // El esquema anterior no tiene las columnas nuevas: insertar con su contrato real.
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO Senas (Id,PagoId,PedidoId,AcuerdoResolucion,ResueltaEn) VALUES ({senaId},{pago.Id},{pedido.Id},{acuerdo},{resueltaEn})");
            db.ChangeTracker.Clear();
            await db.Database.MigrateAsync();
            await db.Database.MigrateAsync();
            var cargo = await db.Cargos.SingleAsync(x => x.PedidoId == pedido.Id);
            var conservado = await db.Pedidos.SingleAsync(x => x.Id == pedido.Id);
            if (cargo.Importe != 80.50m || conservado.MargenEstimadoConfirmado != 20.50m)
                throw new Exception("La actualización alteró los importes históricos.");
            if ((await db.DetallesPedido.SingleAsync(x => x.PedidoId == pedido.Id)).CantidadAcordada != 2)
                throw new Exception("Sprint 6: la cantidad acordada de un pedido existente debe ser la confirmada.");
            Console.WriteLine("OK MIGRACIÓN · Sprint 6: la cantidad acordada de los pedidos existentes es la confirmada.");
            var sena = await db.Senas.SingleAsync(x => x.Id == senaId);
            var pagoConservado = await db.Pagos.SingleAsync(x => x.Id == pago.Id);
            if (sena.AcuerdoResolucion != acuerdo || sena.ResueltaEn is null || sena.ImporteDevuelto is not null || sena.FechaDevolucion is not null
                || sena.MedioDevolucion is not null || sena.ReferenciaDevolucion is not null || sena.ResponsableDevolucionId is not null
                || pagoConservado.Importe != 25 || pagoConservado.Anulado)
                throw new Exception("La migración modificó la seña histórica o inventó una devolución.");
            Console.WriteLine("OK MIGRACIÓN · Seña previa conserva pago y acuerdo; columnas de devolución vacías sin inventar movimientos.");
            Console.WriteLine("OK MIGRACIÓN · Base Sprint 1 con pedido existente actualizada dos veces; cargo 80,50 y margen 20,50 conservados.");
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }
}

/// <summary>
/// El modelo actual sin las columnas que llegaron después del Sprint 1 (las de la eliminación lógica, v5.3.0), para
/// insertar datos en una base que todavía tiene el esquema del Sprint 1. Solo sirve para escribir: las migraciones se
/// aplican con <see cref="SgcpContext"/>.
/// </summary>
internal sealed class ContextoSprint1(DbContextOptions<SgcpContext> opciones) : SgcpContext(opciones)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        foreach (var entidad in modelBuilder.Model.GetEntityTypes().Where(e => typeof(SGCP.Api.Dominio.IEliminable).IsAssignableFrom(e.ClrType)).ToList())
            foreach (var columna in new[] { "EliminadoEn", "EliminadoPorId", "MotivoEliminacion" })
                modelBuilder.Entity(entidad.ClrType).Ignore(columna);
        // Sprint 6: la cantidad acordada llega con la reserva automática.
        modelBuilder.Entity<DetallePedido>().Ignore(x => x.CantidadAcordada);
        // Sprint 6: el porcentaje del descuento por fidelidad.
        modelBuilder.Entity<Pedido>().Ignore(x => x.DescuentoFidelidad);
        // Sprint 6: número automático del pago y comprobante del banco.
        modelBuilder.Entity<Pago>().Ignore(x => x.Comprobante);
        modelBuilder.Entity<Pago>().Ignore(x => x.ClaveOperacion);
        // Sprint 6: correo del cliente (para su cuenta del portal).
        modelBuilder.Entity<Cliente>().Ignore(x => x.Correo);
        // Sprint 6: seguimiento del pedido.
        modelBuilder.Entity<Pedido>().Ignore(x => x.CodigoSeguimiento);
        modelBuilder.Entity<Entrega>().Ignore(x => x.PreparadaEn);
        modelBuilder.Entity<Entrega>().Ignore(x => x.DespachadaEn);
        // Sprint 6: stock mínimo del producto.
        modelBuilder.Entity<Producto>().Ignore(x => x.StockMinimo);
        // Sprint 6: promociones (un solo descuento por pedido).
        modelBuilder.Entity<Pedido>().Ignore(x => x.DescuentoCupon);
        // CuponId es la clave de una relación: se quita la relación antes de ignorar la columna.
        var pedido = modelBuilder.Entity<Pedido>().Metadata;
        foreach (var fk in pedido.GetForeignKeys().Where(f => f.Properties.Any(c => c.Name == nameof(Pedido.CuponId))).ToList())
            pedido.RemoveForeignKey(fk);
        modelBuilder.Entity<Pedido>().Ignore(x => x.CuponId);
        modelBuilder.Entity<DetallePedido>().Ignore(x => x.DescuentoOferta);
        modelBuilder.Entity<Cotizacion>().Ignore(x => x.Cupon);
        // Sprint 6: consentimiento para recibir ofertas y dispositivo de la sesión.
        modelBuilder.Entity<Cliente>().Ignore(x => x.RecibeOfertas);
        modelBuilder.Entity<Cliente>().Ignore(x => x.RecibeOfertasDesde);
        modelBuilder.Entity<Sesion>().Ignore(x => x.Dispositivo);
        // Sprint 6 · Catálogo sin señal: versión del producto y datos de registro del precio.
        modelBuilder.Entity<Producto>().Ignore(x => x.Version);
        modelBuilder.Entity<Producto>().Ignore(x => x.ModificadoEn);
        modelBuilder.Entity<Producto>().Ignore(x => x.ModificadoPorId);
        modelBuilder.Entity<PrecioProducto>().Ignore(x => x.RegistradoEn);
        modelBuilder.Entity<PrecioProducto>().Ignore(x => x.RegistradoPorId);
        modelBuilder.Entity<PrecioProducto>().Ignore(x => x.EscritoEn);
        modelBuilder.Entity<FotoProducto>().Ignore(x => x.ClaveUnica);
    }
}
