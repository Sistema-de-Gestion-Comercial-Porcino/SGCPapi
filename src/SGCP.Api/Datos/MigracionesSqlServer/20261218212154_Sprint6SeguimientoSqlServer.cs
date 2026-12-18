using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SGCP.Api.Datos.MigracionesSqlServer
{
    /// <inheritdoc />
    public partial class Sprint6SeguimientoSqlServer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CodigoSeguimiento",
                table: "Pedidos",
                type: "nvarchar(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DespachadaEn",
                table: "Entregas",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PreparadaEn",
                table: "Entregas",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Pedidos_CodigoSeguimiento",
                table: "Pedidos",
                column: "CodigoSeguimiento",
                unique: true,
                filter: "[CodigoSeguimiento] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Pedidos_CodigoSeguimiento",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "CodigoSeguimiento",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "DespachadaEn",
                table: "Entregas");

            migrationBuilder.DropColumn(
                name: "PreparadaEn",
                table: "Entregas");
        }
    }
}
