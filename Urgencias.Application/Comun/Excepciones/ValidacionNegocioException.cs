namespace Urgencias.Application.Comun.Excepciones;

/// <summary>
/// Se lanza cuando los datos de entrada de un Command o Query no cumplen las reglas de validación (HTTP 400).
/// </summary>
public sealed class ValidacionNegocioException : Exception
{
    public ValidacionNegocioException(IDictionary<string, string[]> errores)
        : base("Uno o más campos no son válidos.")
    {
        Errores = new Dictionary<string, string[]>(errores);
    }

    public IReadOnlyDictionary<string, string[]> Errores { get; }
}
