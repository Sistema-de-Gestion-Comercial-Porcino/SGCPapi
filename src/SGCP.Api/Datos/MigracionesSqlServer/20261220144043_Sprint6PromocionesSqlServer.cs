using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SGCP.Api.Datos.MigracionesSqlServer
{
    /// <inheritdoc />
    public partial class Sprint6PromocionesSqlServer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CuponId",
                table: "Pedidos",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DescuentoCupon",
                table: "Pedidos",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "DescuentoOferta",
                table: "DetallesPedido",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "Cupon",
                table: "Cotizaciones",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "AvisosDisponibilidad",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProductoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClienteId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreadoEn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AvisadoEn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AvisadoPorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Cancelado = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AvisosDisponibilidad", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AvisosDisponibilidad_Clientes_ClienteId",
                        column: x => x.ClienteId,
                        principalTable: "Clientes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AvisosDisponibilidad_Productos_ProductoId",
                        column: x => x.ProductoId,
                        principalTable: "Productos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Promociones",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Tipo = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    Nombre = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Codigo = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    ProductoId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Porcentaje = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    Desde = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Hasta = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UsosMaximos = table.Column<int>(type: "int", nullable: true),
                    Usos = table.Column<int>(type: "int", nullable: false),
                    Activa = table.Column<bool>(type: "bit", nullable: false),
                    CreadaEn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreadaPorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Promociones", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Promociones_Productos_ProductoId",
                        column: x => x.ProductoId,
                        principalTable: "Productos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SolicitudesAtencion",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClienteId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Tema = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Mensaje = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    PrefiereLlamada = table.Column<bool>(type: "bit", nullable: false),
                    Estado = table.Column<string>(type: "nvarchar(12)", maxLength: 12, nullable: false),
                    CreadaEn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AtendidaEn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AtendidaPorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Respuesta = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SolicitudesAtencion", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SolicitudesAtencion_Clientes_ClienteId",
                        column: x => x.ClienteId,
                        principalTable: "Clientes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Pedidos_CuponId",
                table: "Pedidos",
                column: "CuponId");

            migrationBuilder.CreateIndex(
                name: "IX_AvisosDisponibilidad_ClienteId_ProductoId",
                table: "AvisosDisponibilidad",
                columns: new[] { "ClienteId", "ProductoId" });

            migrationBuilder.CreateIndex(
                name: "IX_AvisosDisponibilidad_ProductoId_AvisadoEn",
                table: "AvisosDisponibilidad",
                columns: new[] { "ProductoId", "AvisadoEn" });

            migrationBuilder.CreateIndex(
                name: "IX_Promociones_Codigo",
                table: "Promociones",
                column: "Codigo",
                unique: true,
                filter: "[Codigo] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Promociones_ProductoId",
                table: "Promociones",
                column: "ProductoId");

            migrationBuilder.CreateIndex(
                name: "IX_Promociones_Tipo_Activa_Hasta",
                table: "Promociones",
                columns: new[] { "Tipo", "Activa", "Hasta" });

            migrationBuilder.CreateIndex(
                name: "IX_SolicitudesAtencion_ClienteId",
                table: "SolicitudesAtencion",
                column: "ClienteId");

            migrationBuilder.CreateIndex(
                name: "IX_SolicitudesAtencion_Estado_CreadaEn",
                table: "SolicitudesAtencion",
                columns: new[] { "Estado", "CreadaEn" });

            migrationBuilder.AddForeignKey(
                name: "FK_Pedidos_Promociones_CuponId",
                table: "Pedidos",
                column: "CuponId",
                principalTable: "Promociones",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Pedidos_Promociones_CuponId",
                table: "Pedidos");

            migrationBuilder.DropTable(
                name: "AvisosDisponibilidad");

            migrationBuilder.DropTable(
                name: "Promociones");

            migrationBuilder.DropTable(
                name: "SolicitudesAtencion");

            migrationBuilder.DropIndex(
                name: "IX_Pedidos_CuponId",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "CuponId",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "DescuentoCupon",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "DescuentoOferta",
                table: "DetallesPedido");

            migrationBuilder.DropColumn(
                name: "Cupon",
                table: "Cotizaciones");
        }
    }
}
