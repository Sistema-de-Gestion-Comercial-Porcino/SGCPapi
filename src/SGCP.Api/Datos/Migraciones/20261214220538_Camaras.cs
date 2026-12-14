using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SGCP.Api.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class Camaras : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CamaraId",
                table: "Existencias",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CamaraId",
                table: "ControlesFrio",
                type: "char(36)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Camaras",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    Codigo = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    Nombre = table.Column<string>(type: "varchar(80)", maxLength: 80, nullable: false),
                    Tipo = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    CapacidadKg = table.Column<decimal>(type: "decimal(12,3)", precision: 12, scale: 3, nullable: false),
                    TemperaturaMinima = table.Column<decimal>(type: "decimal(6,2)", precision: 6, scale: 2, nullable: true),
                    TemperaturaMaxima = table.Column<decimal>(type: "decimal(6,2)", precision: 6, scale: 2, nullable: true),
                    Activa = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    EliminadoEn = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    EliminadoPorId = table.Column<Guid>(type: "char(36)", nullable: true),
                    MotivoEliminacion = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Camaras", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_Existencias_CamaraId",
                table: "Existencias",
                column: "CamaraId");

            migrationBuilder.CreateIndex(
                name: "IX_ControlesFrio_CamaraId",
                table: "ControlesFrio",
                column: "CamaraId");

            migrationBuilder.CreateIndex(
                name: "IX_Camaras_Codigo",
                table: "Camaras",
                column: "Codigo",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_ControlesFrio_Camaras_CamaraId",
                table: "ControlesFrio",
                column: "CamaraId",
                principalTable: "Camaras",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Existencias_Camaras_CamaraId",
                table: "Existencias",
                column: "CamaraId",
                principalTable: "Camaras",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ControlesFrio_Camaras_CamaraId",
                table: "ControlesFrio");

            migrationBuilder.DropForeignKey(
                name: "FK_Existencias_Camaras_CamaraId",
                table: "Existencias");

            migrationBuilder.DropTable(
                name: "Camaras");

            migrationBuilder.DropIndex(
                name: "IX_Existencias_CamaraId",
                table: "Existencias");

            migrationBuilder.DropIndex(
                name: "IX_ControlesFrio_CamaraId",
                table: "ControlesFrio");

            migrationBuilder.DropColumn(
                name: "CamaraId",
                table: "Existencias");

            migrationBuilder.DropColumn(
                name: "CamaraId",
                table: "ControlesFrio");
        }
    }
}
