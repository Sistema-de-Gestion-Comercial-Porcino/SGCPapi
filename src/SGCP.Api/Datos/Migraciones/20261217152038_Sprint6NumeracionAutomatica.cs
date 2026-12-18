using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SGCP.Api.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class Sprint6NumeracionAutomatica : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ClaveOperacion",
                table: "Pagos",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Comprobante",
                table: "Pagos",
                type: "varchar(80)",
                maxLength: 80,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_Pagos_ClaveOperacion",
                table: "Pagos",
                column: "ClaveOperacion");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Pagos_ClaveOperacion",
                table: "Pagos");

            migrationBuilder.DropColumn(
                name: "ClaveOperacion",
                table: "Pagos");

            migrationBuilder.DropColumn(
                name: "Comprobante",
                table: "Pagos");
        }
    }
}
