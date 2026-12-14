using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SGCP.Api.Datos.MigracionesSqlServer
{
    /// <inheritdoc />
    public partial class DevolucionesSenasSqlServer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "FechaDevolucion",
                table: "Senas",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ImporteDevuelto",
                table: "Senas",
                type: "decimal(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MedioDevolucion",
                table: "Senas",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferenciaDevolucion",
                table: "Senas",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ResponsableDevolucionId",
                table: "Senas",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Senas_FechaDevolucion",
                table: "Senas",
                column: "FechaDevolucion");

            migrationBuilder.CreateIndex(
                name: "IX_Senas_ResponsableDevolucionId",
                table: "Senas",
                column: "ResponsableDevolucionId");

            migrationBuilder.AddForeignKey(
                name: "FK_Senas_Usuarios_ResponsableDevolucionId",
                table: "Senas",
                column: "ResponsableDevolucionId",
                principalTable: "Usuarios",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Senas_Usuarios_ResponsableDevolucionId",
                table: "Senas");

            migrationBuilder.DropIndex(
                name: "IX_Senas_FechaDevolucion",
                table: "Senas");

            migrationBuilder.DropIndex(
                name: "IX_Senas_ResponsableDevolucionId",
                table: "Senas");

            migrationBuilder.DropColumn(
                name: "FechaDevolucion",
                table: "Senas");

            migrationBuilder.DropColumn(
                name: "ImporteDevuelto",
                table: "Senas");

            migrationBuilder.DropColumn(
                name: "MedioDevolucion",
                table: "Senas");

            migrationBuilder.DropColumn(
                name: "ReferenciaDevolucion",
                table: "Senas");

            migrationBuilder.DropColumn(
                name: "ResponsableDevolucionId",
                table: "Senas");
        }
    }
}
