using SGCP.Api.Comun;
using SGCP.Api.Dominio.Entidades;
using SGCP.Api.Dominio.Enumeraciones;

namespace SGCP.Api.Patrones.Comercial;

public interface IEstrategiaCondicion
{
    FormaPago Modalidad
    {
        get;
    }
    void Validar(CondicionPago condicion, decimal saldo);
}

public class CondicionContado : IEstrategiaCondicion
{
    public FormaPago Modalidad => FormaPago.CONTADO;
    void Validar(CondicionPago condicion, decimal saldo);
}

public class CondicionCredito : IEstrategiaCondicion
{
    public FormaPago Modalidad => FormaPago.CREDITO_ACORDADO;
    void Validar(CondicionPago condicion, decimal saldo);
}

public class SelectorCondicion(IEnumerable<IEstrategiaCondicion> estrategias)
{
    private readonly IReadOnlyDictionary<FormaPago, IEstrategiaCondicion> disponibles = estrategias.ToDictionary(x => x.Modalidad);
    public IEstrategiaCondicion Para(FormaPago forma) => disponibles.TryGetValue(forma, out var estrategia)
        ? estrategia : throw new ReglaException("CONDICION_NO_DISPONIBLE", "La condición de pago no está implementada.").ConDetalle("CondicionPago", null, "Condición de pago del pedido seleccionado");
}
