using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SGCP.Api.Datos.Migraciones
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
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Usuarios",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Usuarios",
                type: "varchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "Transportes",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Transportes",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Transportes",
                type: "varchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "Senas",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Senas",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Senas",
                type: "varchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "SeguimientosCobro",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "SeguimientosCobro",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "SeguimientosCobro",
                type: "varchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "Rutas",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Rutas",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Rutas",
                type: "varchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "Reservas",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Reservas",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Reservas",
                type: "varchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "Productos",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Productos",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Productos",
                type: "varchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "PreciosProducto",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "PreciosProducto",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "PreciosProducto",
                type: "varchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "Pesajes",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Pesajes",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Pesajes",
                type: "varchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "Pedidos",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Pedidos",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Pedidos",
                type: "varchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "Pagos",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Pagos",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Pagos",
                type: "varchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "OrdenesProduccion",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "OrdenesProduccion",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "OrdenesProduccion",
                type: "varchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "Lotes",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Lotes",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Lotes",
                type: "varchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "Incidencias",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Incidencias",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Incidencias",
                type: "varchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "Entregas",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Entregas",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Entregas",
                type: "varchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "EntradasInventario",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "EntradasInventario",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "EntradasInventario",
                type: "varchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "Cotizaciones",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Cotizaciones",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Cotizaciones",
                type: "varchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "ControlesSanitarios",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "ControlesSanitarios",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "ControlesSanitarios",
                type: "varchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "ControlesFrio",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "ControlesFrio",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "ControlesFrio",
                type: "varchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "Clientes",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Clientes",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Clientes",
                type: "varchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "ClasificacionesProducto",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "ClasificacionesProducto",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "ClasificacionesProducto",
                type: "varchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "Cargos",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Cargos",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Cargos",
                type: "varchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "EliminadoEn",
                table: "Animales",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EliminadoPorId",
                table: "Animales",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoEliminacion",
                table: "Animales",
                type: "varchar(1000)",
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
