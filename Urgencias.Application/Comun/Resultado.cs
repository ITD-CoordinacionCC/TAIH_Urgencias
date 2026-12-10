namespace Urgencias.Application.Comun;

/// <summary>
/// Envoltorio estándar de respuesta para casos de uso de negocio.
/// Evita usar excepciones para flujos esperados (por ejemplo, rechazo por derechohabiencia vencida).
/// </summary>
public sealed record Resultado<T>
{
    public bool Exito { get; init; }
    public T? Valor { get; init; }
    public string? CodigoError { get; init; }
    public string? MensajeError { get; init; }

    public static Resultado<T> Ok(T valor) => new()
    {
        Exito = true,
        Valor = valor
    };

    public static Resultado<T> Fallo(string codigoError, string mensajeError, T? valor = default) => new()
    {
        Exito = false,
        CodigoError = codigoError,
        MensajeError = mensajeError,
        Valor = valor
    };
}
