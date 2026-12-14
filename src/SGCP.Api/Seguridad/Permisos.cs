namespace SGCP.Api.Seguridad;

public static class Permisos
{
    public static readonly string[] Todos = ["usuarios.consultar",
            "usuarios.administrar", "auditoria.consultar",
            "clientes.consultar",
            "clientes.administrar",
            "catalogo.consultar",
            "catalogo.administrar",
            "costos.consultar",
            "costos.administrar",
            "cotizaciones.consultar",
            "cotizaciones.solicitar",
            "cotizaciones.administrar",
            "cotizaciones.responder",
            "pedidos.consultar",
            "pedidos.administrar",
            "operacion.consultar", "precios.consultar", "produccion.consultar", "produccion.administrar",
            "inventario.consultar", "inventario.administrar", "frio.administrar", "cargos.administrar",
            "pagos.administrar", "saldos.consultar", "entregas.administrar", "entregas.revisar", "entregas.atender", "entregas.repartir",
            "reportes.consultar", "fiscal.administrar",
            // Eliminar cualquier registro (físico o a la papelera). Solo SUPERADMIN y PROPIETARIO, que reciben todos los permisos.
            "registros.eliminar"];
}
