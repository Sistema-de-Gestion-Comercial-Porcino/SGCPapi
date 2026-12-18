using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SGCP.Api.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class Sprint6Seguimiento : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CodigoSeguimiento",
                table: "Pedidos",
                type: "varchar(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DespachadaEn",
                table: "Entregas",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PreparadaEn",
                table: "Entregas",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Pedidos_CodigoSeguimiento",
                table: "Pedidos",
                column: "CodigoSeguimiento",
                unique: true);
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
