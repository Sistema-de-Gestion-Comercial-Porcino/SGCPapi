using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SGCP.Api.Datos.MigracionesSqlServer
{
    /// <inheritdoc />
    public partial class Sprint6SeguimientoLargoSqlServer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // El índice único filtrado se quita y se vuelve a crear alrededor del cambio de largo.
            migrationBuilder.DropIndex(
                name: "IX_Pedidos_CodigoSeguimiento",
                table: "Pedidos");

            migrationBuilder.AlterColumn<string>(
                name: "CodigoSeguimiento",
                table: "Pedidos",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(12)",
                oldMaxLength: 12,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Pedidos_CodigoSeguimiento",
                table: "Pedidos",
                column: "CodigoSeguimiento",
                unique: true,
                filter: "[CodigoSeguimiento] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // El índice único filtrado se quita y se vuelve a crear alrededor del cambio de largo.
            migrationBuilder.DropIndex(
                name: "IX_Pedidos_CodigoSeguimiento",
                table: "Pedidos");

            migrationBuilder.AlterColumn<string>(
                name: "CodigoSeguimiento",
                table: "Pedidos",
                type: "nvarchar(12)",
                maxLength: 12,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Pedidos_CodigoSeguimiento",
                table: "Pedidos",
                column: "CodigoSeguimiento",
                unique: true,
                filter: "[CodigoSeguimiento] IS NOT NULL");
        }
    }
}
