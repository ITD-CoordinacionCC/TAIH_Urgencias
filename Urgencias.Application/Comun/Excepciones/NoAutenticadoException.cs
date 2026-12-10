namespace Urgencias.Application.Comun.Excepciones;

/// <summary>
/// Se lanza cuando la petición no cuenta con un usuario autenticado válido (HTTP 401).
/// </summary>
public sealed class NoAutenticadoException : Exception
{
    public NoAutenticadoException(string mensaje = "Se requiere autenticación para realizar esta operación.")
        : base(mensaje)
    {
    }
}
