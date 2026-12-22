namespace SGCP.Api.Dominio.Entidades;

/// <summary>
/// Sprint 6 · Foto de un producto para la tienda pública y su ficha. La imagen llega ya reducida desde el navegador
/// (lado mayor de 1600 px) y se guarda en la base: así sobrevive a cada despliegue sin depender de un disco del servidor.
/// La de menor <see cref="Orden"/> es la portada. Cada foto tiene su propio identificador: si se cambia, cambia la dirección,
/// por eso se puede guardar en caché para siempre.
/// </summary>
public class FotoProducto
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProductoId { get; set; }
    public int Orden { get; set; }
    /// <summary>image/jpeg, image/png o image/webp, según los primeros bytes del archivo (no según lo que diga el navegador).</summary>
    public string Tipo { get; set; } = string.Empty;
    public byte[] Datos { get; set; } = [];
    public int Tamano { get; set; }
    public DateTime SubidaEn { get; set; }
    public Guid SubidaPorId { get; set; }
    /// <summary>Sprint 6 · Clave que pone la app al tomar la foto sin señal: si la subida se repite, no se guarda dos veces.</summary>
    public Guid? ClaveUnica { get; set; }
}
