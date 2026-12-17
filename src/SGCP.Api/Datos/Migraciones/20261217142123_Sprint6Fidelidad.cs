using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SGCP.Api.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class Sprint6Fidelidad : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "DescuentoFidelidad",
                table: "Pedidos",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "ConfiguracionesFidelidad",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    Activa = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    MesesAntiguedad = table.Column<int>(type: "int", nullable: false),
                    PedidosMinimos = table.Column<int>(type: "int", nullable: false),
                    Porcentaje = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    ActualizadaEn = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ActualizadaPorId = table.Column<Guid>(type: "char(36)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConfiguracionesFidelidad", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ConfiguracionesFidelidad_Usuarios_ActualizadaPorId",
                        column: x => x.ActualizadaPorId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.InsertData(
                table: "ConfiguracionesFidelidad",
                columns: new[] { "Id", "Activa", "ActualizadaEn", "ActualizadaPorId", "MesesAntiguedad", "PedidosMinimos", "Porcentaje" },
                values: new object[] { 1, true, null, null, 6, 5, 5m });

            migrationBuilder.CreateIndex(
                name: "IX_ConfiguracionesFidelidad_ActualizadaPorId",
                table: "ConfiguracionesFidelidad",
                column: "ActualizadaPorId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ConfiguracionesFidelidad");

            migrationBuilder.DropColumn(
                name: "DescuentoFidelidad",
                table: "Pedidos");
        }
    }
}
