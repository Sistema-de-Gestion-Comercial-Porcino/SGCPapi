namespace SGCP.Api.Contratos.Respuestas;

public record ErrorRespuesta(string Codigo, string Mensaje, object[] Detalles);
/// <summary>Resultado de un DELETE: FISICO si el registro se borró de la base; LOGICO si pasó a la papelera por sus vínculos
/// (por ejemplo «pedidos», «pagos»).</summary>
public record EliminacionRespuesta(string Modo, string[] Vinculos);
public record ResultadoPaginado<T>(IReadOnlyList<T> Elementos, int Pagina, int TamanoPagina, int TotalRegistros, int TotalPaginas);
public record UsuarioResumen(Guid Id, string Nombre, string Login, string[] Roles, string[] Permisos, Guid? ClienteId);
public record AccesoRespuesta(string Token, DateTime Expira, UsuarioResumen Usuario);
