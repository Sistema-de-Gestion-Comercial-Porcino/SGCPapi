using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SGCP.Api.Datos.Migraciones
{
    public partial class NotasVenta : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "NotasVenta",
                columns: table => new
                {
                    Id = table.Column<Guid>(name: "Id", type: "char(36)", nullable: false),
                    Numero = table.Column<int>(name: "Numero", type: "int", nullable: false),
                    Codigo = table.Column<string>(name: "Codigo", type: "varchar(20)", maxLength: 20, nullable: false),
                    PedidoId = table.Column<Guid>(name: "PedidoId", type: "char(36)", nullable: false),
                    ClienteId = table.Column<Guid>(name: "ClienteId", type: "char(36)", nullable: false),
                    NombreCliente = table.Column<string>(name: "NombreCliente", type: "varchar(200)", maxLength: 200, nullable: false),
                    DocumentoCliente = table.Column<string>(name: "DocumentoCliente", type: "varchar(40)", maxLength: 40, nullable: false),
                    DireccionCliente = table.Column<string>(name: "DireccionCliente", type: "varchar(300)", maxLength: 300, nullable: false),
                    Fecha = table.Column<DateTime>(name: "Fecha", type: "datetime(6)", nullable: false),
                    Total = table.Column<decimal>(name: "Total", type: "decimal(12,2)", precision: 12, scale: 2, nullable: false),
                    EmitidaPorId = table.Column<Guid>(name: "EmitidaPorId", type: "char(36)", nullable: false),
                    Anulada = table.Column<bool>(name: "Anulada", type: "tinyint(1)", nullable: false),
                    MotivoAnulacion = table.Column<string>(name: "MotivoAnulacion", type: "varchar(1000)", maxLength: 1000, nullable: false),
                    AnuladaEn = table.Column<DateTime>(name: "AnuladaEn", type: "datetime(6)", nullable: true),
                    AnuladaPorId = table.Column<Guid>(name: "AnuladaPorId", type: "char(36)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NotasVenta", x => x.Id);
                    table.ForeignKey("FK_NotasVenta_Clientes_ClienteId", x => x.ClienteId, "Clientes", "Id", onDelete: ReferentialAction.Restrict);
                    table.ForeignKey("FK_NotasVenta_Usuarios_AnuladaPorId", x => x.AnuladaPorId, "Usuarios", "Id", onDelete: ReferentialAction.Restrict);
                    table.ForeignKey("FK_NotasVenta_Usuarios_EmitidaPorId", x => x.EmitidaPorId, "Usuarios", "Id", onDelete: ReferentialAction.Restrict);
                    table.ForeignKey("FK_NotasVenta_Pedidos_PedidoId", x => x.PedidoId, "Pedidos", "Id", onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "NotasVentaLineas",
                columns: table => new
                {
                    Id = table.Column<Guid>(name: "Id", type: "char(36)", nullable: false),
                    NotaVentaId = table.Column<Guid>(name: "NotaVentaId", type: "char(36)", nullable: false),
                    Orden = table.Column<int>(name: "Orden", type: "int", nullable: false),
                    Cantidad = table.Column<decimal>(name: "Cantidad", type: "decimal(12,3)", precision: 12, scale: 3, nullable: false),
                    Unidad = table.Column<string>(name: "Unidad", type: "varchar(10)", maxLength: 10, nullable: false),
                    Concepto = table.Column<string>(name: "Concepto", type: "varchar(300)", maxLength: 300, nullable: false),
                    PrecioUnitario = table.Column<decimal>(name: "PrecioUnitario", type: "decimal(12,2)", precision: 12, scale: 2, nullable: false),
                    Subtotal = table.Column<decimal>(name: "Subtotal", type: "decimal(12,2)", precision: 12, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NotasVentaLineas", x => x.Id);
                    table.ForeignKey("FK_NotasVentaLineas_NotasVenta_NotaVentaId", x => x.NotaVentaId, "NotasVenta", "Id", onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex("IX_NotasVenta_AnuladaPorId", "NotasVenta", "AnuladaPorId");
            migrationBuilder.CreateIndex("IX_NotasVenta_ClienteId_Fecha", "NotasVenta", new[] { "ClienteId", "Fecha" });
            migrationBuilder.CreateIndex("IX_NotasVenta_EmitidaPorId", "NotasVenta", "EmitidaPorId");
            migrationBuilder.CreateIndex("IX_NotasVenta_Numero", "NotasVenta", "Numero", unique: true);
            migrationBuilder.CreateIndex("IX_NotasVenta_PedidoId_Anulada", "NotasVenta", new[] { "PedidoId", "Anulada" });
            migrationBuilder.CreateIndex("IX_NotasVenta_Codigo", "NotasVenta", "Codigo", unique: true);
            migrationBuilder.CreateIndex("IX_NotasVentaLineas_NotaVentaId_Orden", "NotasVentaLineas", new[] { "NotaVentaId", "Orden" });
            migrationBuilder.Sql("ALTER TABLE `NotasVenta` CONVERT TO CHARACTER SET utf8mb4;");
            migrationBuilder.Sql("ALTER TABLE `NotasVentaLineas` CONVERT TO CHARACTER SET utf8mb4;");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "NotasVentaLineas");
            migrationBuilder.DropTable(name: "NotasVenta");
        }
    }
}
