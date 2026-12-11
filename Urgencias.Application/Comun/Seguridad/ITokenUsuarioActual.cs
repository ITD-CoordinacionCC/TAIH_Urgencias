namespace Urgencias.Application.Comun.Seguridad;

/// <summary>
/// JWT de la persona que está usando Urgencias (no el token de servicio del módulo).
/// Lo piden los módulos que registran una acción a nombre de una persona, como el acuse de alertas
/// de Almacén. Null si la sesión no trae token (por ejemplo, el acceso de prueba en Development).
/// </summary>
public interface ITokenUsuarioActual
{
    Task<string?> ObtenerAccessTokenAsync();
}
