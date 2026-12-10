namespace Urgencias.Application.Comun.Excepciones;

/// <summary>
/// Se lanza cuando el usuario autenticado no tiene un rol autorizado para la operación (HTTP 403).
/// </summary>
public sealed class AccesoDenegadoException : Exception
{
    public AccesoDenegadoException(string mensaje = "No cuenta con permisos para realizar esta operación.")
        : base(mensaje)
    {
    }
}
