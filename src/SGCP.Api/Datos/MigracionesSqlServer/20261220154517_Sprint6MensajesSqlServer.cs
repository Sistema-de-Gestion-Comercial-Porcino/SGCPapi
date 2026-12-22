using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SGCP.Api.Datos.MigracionesSqlServer
{
    /// <inheritdoc />
    public partial class Sprint6MensajesSqlServer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MensajesEnviados",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Clave = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Referencia = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    ClienteId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Canal = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    EnviadoEn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EnviadoPorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MensajesEnviados", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PlantillasMensaje",
                columns: table => new
                {
                    Clave = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Texto = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    ActualizadaEn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ActualizadaPorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlantillasMensaje", x => x.Clave);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MensajesEnviados_Clave_Referencia_EnviadoEn",
                table: "MensajesEnviados",
                columns: new[] { "Clave", "Referencia", "EnviadoEn" });

            migrationBuilder.CreateIndex(
                name: "IX_MensajesEnviados_EnviadoEn",
                table: "MensajesEnviados",
                column: "EnviadoEn");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MensajesEnviados");

            migrationBuilder.DropTable(
                name: "PlantillasMensaje");
        }
    }
}
