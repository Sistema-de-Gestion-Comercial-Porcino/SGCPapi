using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SGCP.Api.Datos.MigracionesSqlServer
{
    /// <inheritdoc />
    public partial class EliminacionLogica : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "Usuarios",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Usuarios",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Usuarios",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "Transportes",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Transportes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Transportes",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "Senas",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Senas",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Senas",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "SeguimientosCobro",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "SeguimientosCobro",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "SeguimientosCobro",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "Rutas",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Rutas",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Rutas",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "Reservas",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Reservas",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Reservas",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "Productos",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Productos",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Productos",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "PreciosProducto",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "PreciosProducto",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "PreciosProducto",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "Pesajes",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Pesajes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Pesajes",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "Pedidos",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Pedidos",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Pedidos",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "Pagos",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Pagos",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Pagos",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "OrdenesProduccion",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "OrdenesProduccion",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "OrdenesProduccion",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "Lotes",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Lotes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Lotes",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "Incidencias",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Incidencias",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Incidencias",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "Entregas",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Entregas",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Entregas",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "EntradasInventario",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "EntradasInventario",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "EntradasInventario",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "Cotizaciones",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Cotizaciones",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Cotizaciones",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "ControlesSanitarios",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "ControlesSanitarios",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "ControlesSanitarios",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "ControlesFrio",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "ControlesFrio",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "ControlesFrio",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "Clientes",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Clientes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Clientes",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "ClasificacionesProducto",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "ClasificacionesProducto",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "ClasificacionesProducto",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "Cargos",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Cargos",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Cargos",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "Animales",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Animales",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Animales",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EliminadoEn",
                table: "Usuarios");

            migrationBuilder.DropColumn(
                name: "EliminadoPorId",
                table: "Usuarios");

            migrationBuilder.DropColumn(
                name: "MotivoEliminacion",
                table: "Usuarios");

            migrationBuilder.DropColumn(
                name: "EliminadoEn",
                table: "Transportes");

            migrationBuilder.DropColumn(
                name: "EliminadoPorId",
                table: "Transportes");

            migrationBuilder.DropColumn(
                name: "MotivoEliminacion",
                table: "Transportes");

            migrationBuilder.DropColumn(
                name: "EliminadoEn",
                table: "Senas");

            migrationBuilder.DropColumn(
                name: "EliminadoPorId",
                table: "Senas");

            migrationBuilder.DropColumn(
                name: "MotivoEliminacion",
                table: "Senas");

            migrationBuilder.DropColumn(
                name: "EliminadoEn",
                table: "SeguimientosCobro");

            migrationBuilder.DropColumn(
                name: "EliminadoPorId",
                table: "SeguimientosCobro");

            migrationBuilder.DropColumn(
                name: "MotivoEliminacion",
                table: "SeguimientosCobro");

            migrationBuilder.DropColumn(
                name: "EliminadoEn",
                table: "Rutas");

            migrationBuilder.DropColumn(
                name: "EliminadoPorId",
                table: "Rutas");

            migrationBuilder.DropColumn(
                name: "MotivoEliminacion",
                table: "Rutas");

            migrationBuilder.DropColumn(
                name: "EliminadoEn",
                table: "Reservas");

            migrationBuilder.DropColumn(
                name: "EliminadoPorId",
                table: "Reservas");

            migrationBuilder.DropColumn(
                name: "MotivoEliminacion",
                table: "Reservas");

            migrationBuilder.DropColumn(
                name: "EliminadoEn",
                table: "Productos");

            migrationBuilder.DropColumn(
                name: "EliminadoPorId",
                table: "Productos");

            migrationBuilder.DropColumn(
                name: "MotivoEliminacion",
                table: "Productos");

            migrationBuilder.DropColumn(
                name: "EliminadoEn",
                table: "PreciosProducto");

            migrationBuilder.DropColumn(
                name: "EliminadoPorId",
                table: "PreciosProducto");

            migrationBuilder.DropColumn(
                name: "MotivoEliminacion",
                table: "PreciosProducto");

            migrationBuilder.DropColumn(
                name: "EliminadoEn",
                table: "Pesajes");

            migrationBuilder.DropColumn(
                name: "EliminadoPorId",
                table: "Pesajes");

            migrationBuilder.DropColumn(
                name: "MotivoEliminacion",
                table: "Pesajes");

            migrationBuilder.DropColumn(
                name: "EliminadoEn",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "EliminadoPorId",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "MotivoEliminacion",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "EliminadoEn",
                table: "Pagos");

            migrationBuilder.DropColumn(
                name: "EliminadoPorId",
                table: "Pagos");

            migrationBuilder.DropColumn(
                name: "MotivoEliminacion",
                table: "Pagos");

            migrationBuilder.DropColumn(
                name: "EliminadoEn",
                table: "OrdenesProduccion");

            migrationBuilder.DropColumn(
                name: "EliminadoPorId",
                table: "OrdenesProduccion");

            migrationBuilder.DropColumn(
                name: "MotivoEliminacion",
                table: "OrdenesProduccion");

            migrationBuilder.DropColumn(
                name: "EliminadoEn",
                table: "Lotes");

            migrationBuilder.DropColumn(
                name: "EliminadoPorId",
                table: "Lotes");

            migrationBuilder.DropColumn(
                name: "MotivoEliminacion",
                table: "Lotes");

            migrationBuilder.DropColumn(
                name: "EliminadoEn",
                table: "Incidencias");

            migrationBuilder.DropColumn(
                name: "EliminadoPorId",
                table: "Incidencias");

            migrationBuilder.DropColumn(
                name: "MotivoEliminacion",
                table: "Incidencias");

            migrationBuilder.DropColumn(
                name: "EliminadoEn",
                table: "Entregas");

            migrationBuilder.DropColumn(
                name: "EliminadoPorId",
                table: "Entregas");

            migrationBuilder.DropColumn(
                name: "MotivoEliminacion",
                table: "Entregas");

            migrationBuilder.DropColumn(
                name: "EliminadoEn",
                table: "EntradasInventario");

            migrationBuilder.DropColumn(
                name: "EliminadoPorId",
                table: "EntradasInventario");

            migrationBuilder.DropColumn(
                name: "MotivoEliminacion",
                table: "EntradasInventario");

            migrationBuilder.DropColumn(
                name: "EliminadoEn",
                table: "Cotizaciones");

            migrationBuilder.DropColumn(
                name: "EliminadoPorId",
                table: "Cotizaciones");

            migrationBuilder.DropColumn(
                name: "MotivoEliminacion",
                table: "Cotizaciones");

            migrationBuilder.DropColumn(
                name: "EliminadoEn",
                table: "ControlesSanitarios");

            migrationBuilder.DropColumn(
                name: "EliminadoPorId",
                table: "ControlesSanitarios");

            migrationBuilder.DropColumn(
                name: "MotivoEliminacion",
                table: "ControlesSanitarios");

            migrationBuilder.DropColumn(
                name: "EliminadoEn",
                table: "ControlesFrio");

            migrationBuilder.DropColumn(
                name: "EliminadoPorId",
                table: "ControlesFrio");

            migrationBuilder.DropColumn(
                name: "MotivoEliminacion",
                table: "ControlesFrio");

            migrationBuilder.DropColumn(
                name: "EliminadoEn",
                table: "Clientes");

            migrationBuilder.DropColumn(
                name: "EliminadoPorId",
                table: "Clientes");

            migrationBuilder.DropColumn(
                name: "MotivoEliminacion",
                table: "Clientes");

            migrationBuilder.DropColumn(
                name: "EliminadoEn",
                table: "ClasificacionesProducto");

            migrationBuilder.DropColumn(
                name: "EliminadoPorId",
                table: "ClasificacionesProducto");

            migrationBuilder.DropColumn(
                name: "MotivoEliminacion",
                table: "ClasificacionesProducto");

            migrationBuilder.DropColumn(
                name: "EliminadoEn",
                table: "Cargos");

            migrationBuilder.DropColumn(
                name: "EliminadoPorId",
                table: "Cargos");

            migrationBuilder.DropColumn(
                name: "MotivoEliminacion",
                table: "Cargos");

            migrationBuilder.DropColumn(
                name: "EliminadoEn",
                table: "Animales");

            migrationBuilder.DropColumn(
                name: "EliminadoPorId",
                table: "Animales");

            migrationBuilder.DropColumn(
                name: "MotivoEliminacion",
                table: "Animales");
        }
    }
}
