using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SGCP.Api.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class Sprint6ClientesYNotaVenta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Condicion",
                table: "NotasVenta",
                type: "varchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PagadoAlEmitir",
                table: "NotasVenta",
                type: "decimal(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "SaldoAlEmitir",
                table: "NotasVenta",
                type: "decimal(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "Vencimiento",
                table: "NotasVenta",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Correo",
                table: "Clientes",
                type: "varchar(180)",
                maxLength: 180,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "InvitacionesPortal",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ClienteId = table.Column<Guid>(type: "char(36)", nullable: false),
                    CodigoHash = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    CreadaEn = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ExpiraEn = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UsadaEn = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    Anulada = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    IntentosFallidos = table.Column<int>(type: "int", nullable: false),
                    CreadaPorId = table.Column<Guid>(type: "char(36)", nullable: false),
                    UsuarioId = table.Column<Guid>(type: "char(36)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InvitacionesPortal", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InvitacionesPortal_Clientes_ClienteId",
                        column: x => x.ClienteId,
                        principalTable: "Clientes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_InvitacionesPortal_Usuarios_CreadaPorId",
                        column: x => x.CreadaPorId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InvitacionesPortal_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "TiposCliente",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    Nombre = table.Column<string>(type: "varchar(60)", maxLength: 60, nullable: false),
                    Descripcion = table.Column<string>(type: "varchar(250)", maxLength: 250, nullable: false),
                    Activo = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    CreadoEn = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TiposCliente", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_InvitacionesPortal_ClienteId_UsadaEn",
                table: "InvitacionesPortal",
                columns: new[] { "ClienteId", "UsadaEn" });

            migrationBuilder.CreateIndex(
                name: "IX_InvitacionesPortal_CreadaPorId",
                table: "InvitacionesPortal",
                column: "CreadaPorId");

            migrationBuilder.CreateIndex(
                name: "IX_InvitacionesPortal_UsuarioId",
                table: "InvitacionesPortal",
                column: "UsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_TiposCliente_Nombre",
                table: "TiposCliente",
                column: "Nombre",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InvitacionesPortal");

            migrationBuilder.DropTable(
                name: "TiposCliente");

            migrationBuilder.DropColumn(
                name: "Condicion",
                table: "NotasVenta");

            migrationBuilder.DropColumn(
                name: "PagadoAlEmitir",
                table: "NotasVenta");

            migrationBuilder.DropColumn(
                name: "SaldoAlEmitir",
                table: "NotasVenta");

            migrationBuilder.DropColumn(
                name: "Vencimiento",
                table: "NotasVenta");

            migrationBuilder.DropColumn(
                name: "Correo",
                table: "Clientes");
        }
    }
}
