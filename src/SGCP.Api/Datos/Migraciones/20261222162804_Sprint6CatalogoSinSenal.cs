using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SGCP.Api.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class Sprint6CatalogoSinSenal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ModificadoEn",
                table: "Productos",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ModificadoPorId",
                table: "Productos",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Version",
                table: "Productos",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<DateTime>(
                name: "EscritoEn",
                table: "PreciosProducto",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RegistradoEn",
                table: "PreciosProducto",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RegistradoPorId",
                table: "PreciosProducto",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ClaveUnica",
                table: "FotosProducto",
                type: "char(36)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CambiosCatalogo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ProductoId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Tipo = table.Column<string>(type: "varchar(10)", maxLength: 10, nullable: false),
                    AutorId = table.Column<Guid>(type: "char(36)", nullable: false),
                    EscritoEn = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    RecibidoEn = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Resumen = table.Column<string>(type: "varchar(400)", maxLength: 400, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CambiosCatalogo", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CambiosCatalogo_Productos_ProductoId",
                        column: x => x.ProductoId,
                        principalTable: "Productos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CambiosCatalogo_Usuarios_AutorId",
                        column: x => x.AutorId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_FotosProducto_ClaveUnica",
                table: "FotosProducto",
                column: "ClaveUnica",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CambiosCatalogo_AutorId",
                table: "CambiosCatalogo",
                column: "AutorId");

            migrationBuilder.CreateIndex(
                name: "IX_CambiosCatalogo_ProductoId_RecibidoEn",
                table: "CambiosCatalogo",
                columns: new[] { "ProductoId", "RecibidoEn" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CambiosCatalogo");

            migrationBuilder.DropIndex(
                name: "IX_FotosProducto_ClaveUnica",
                table: "FotosProducto");

            migrationBuilder.DropColumn(
                name: "ModificadoEn",
                table: "Productos");

            migrationBuilder.DropColumn(
                name: "ModificadoPorId",
                table: "Productos");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "Productos");

            migrationBuilder.DropColumn(
                name: "EscritoEn",
                table: "PreciosProducto");

            migrationBuilder.DropColumn(
                name: "RegistradoEn",
                table: "PreciosProducto");

            migrationBuilder.DropColumn(
                name: "RegistradoPorId",
                table: "PreciosProducto");

            migrationBuilder.DropColumn(
                name: "ClaveUnica",
                table: "FotosProducto");
        }
    }
}
