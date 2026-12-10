namespace Urgencias.Web.Comun;

/// <summary>
/// Formato oficial de respuestas de error de CONTRATO-HOSPITAL.md:
/// lista de errores con "code" y "detail".
/// </summary>
public sealed record ErrorContratoItem(string Code, string Detail);

public sealed record RespuestaErrorContrato(IReadOnlyList<ErrorContratoItem> Errors)
{
    public static RespuestaErrorContrato Unico(string code, string detail) =>
        new([new ErrorContratoItem(code, detail)]);
}
