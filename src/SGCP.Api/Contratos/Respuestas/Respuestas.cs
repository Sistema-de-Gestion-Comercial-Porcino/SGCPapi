namespace SGCP.Api.Contratos.Respuestas;

public record ErrorRespuesta(string Codigo, string Mensaje, object[] Detalles);
/// <summary>Resultado de un DELETE: FISICO si el registro se borró de la base; LOGICO si pasó a la papelera por sus vínculos
/// (por ejemplo «pedidos», «pagos»).</summary>
public record EliminacionRespuesta(string Modo, string[] Vinculos);
/// <summary>Un registro en la papelera: tipo, código para reconocerlo, descripción, importe si lo tiene, y quién, cuándo y por qué lo eliminó.</summary>
public record PapeleraElemento(string Tipo, string Etiqueta, Guid Id, string Codigo, string Descripcion, decimal? Importe,
    DateTime EliminadoEn, Guid? EliminadoPorId, string EliminadoPor, string Motivo, bool Restaurable = true);
public record TipoPapeleraRespuesta(string Clave, string Etiqueta);
/// <summary>Resultado de restaurar: el aviso dice lo que no cambió (sigue anulado, sigue inactivo); vacío si no hay nada que avisar.</summary>
public record RestauracionRespuesta(string Tipo, Guid Id, string Aviso);
public record ResultadoPaginado<T>(IReadOnlyList<T> Elementos, int Pagina, int TamanoPagina, int TotalRegistros, int TotalPaginas);
public record UsuarioResumen(Guid Id, string Nombre, string Login, string[] Roles, string[] Permisos, Guid? ClienteId);
public record AccesoRespuesta(string Token, DateTime Expira, UsuarioResumen Usuario);
