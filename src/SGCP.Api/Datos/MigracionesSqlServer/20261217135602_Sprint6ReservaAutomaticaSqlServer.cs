using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SGCP.Api.Datos.MigracionesSqlServer
{
    /// <inheritdoc />
    public partial class Sprint6ReservaAutomaticaSqlServer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "CantidadAcordada",
                table: "DetallesPedido",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: false,
                defaultValue: 0m);
            // La cantidad acordada de los pedidos existentes es la que se confirmó.
            migrationBuilder.Sql("UPDATE [DetallesPedido] SET [CantidadAcordada] = [CantidadConfirmada];");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CantidadAcordada",
                table: "DetallesPedido");
        }
    }
}
