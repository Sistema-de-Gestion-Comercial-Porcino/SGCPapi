using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SGCP.Api.Datos.MigracionesSqlServer
{
    /// <inheritdoc />
    public partial class ResolucionComercialEntrega : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ResolucionComercial",
                table: "Entregas",
                type: "nvarchar(1100)",
                maxLength: 1100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "ResueltaEn",
                table: "Entregas",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ResueltaPorId",
                table: "Entregas",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Entregas_ResueltaPorId",
                table: "Entregas",
                column: "ResueltaPorId");

            migrationBuilder.AddForeignKey(
                name: "FK_Entregas_Usuarios_ResueltaPorId",
                table: "Entregas",
                column: "ResueltaPorId",
                principalTable: "Usuarios",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Entregas_Usuarios_ResueltaPorId",
                table: "Entregas");

            migrationBuilder.DropIndex(
                name: "IX_Entregas_ResueltaPorId",
                table: "Entregas");

            migrationBuilder.DropColumn(
                name: "ResolucionComercial",
                table: "Entregas");

            migrationBuilder.DropColumn(
                name: "ResueltaEn",
                table: "Entregas");

            migrationBuilder.DropColumn(
                name: "ResueltaPorId",
                table: "Entregas");
        }
    }
}
