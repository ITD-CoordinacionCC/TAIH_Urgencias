namespace Urgencias.Web.Seguridad;

/// <summary>
/// Controles anti-abuso para la API (rate limiting, tamaño máximo de cuerpo y timeouts).
/// Todos los umbrales son configurables por variables de entorno para las pruebas de carga con k6.
/// </summary>
public sealed class OpcionesSeguridadApi
{
    public const string Seccion = "SeguridadApi";

    /// <summary>Tamaño máximo permitido del cuerpo JSON en peticiones /api (256 KB por defecto).</summary>
    public long MaxRequestBodyBytes { get; set; } = 262_144;

    /// <summary>Tiempo máximo de vida de una petición HTTP en segundos.</summary>
    public int TimeoutPeticionSegundos { get; set; } = 15;

    public OpcionesRateLimiting RateLimiting { get; set; } = new();
}

public sealed class OpcionesRateLimiting
{
    /// <summary>Máximo de peticiones por ventana por cliente (usuario autenticado o IP).</summary>
    public int PermitLimit { get; set; } = 120;

    /// <summary>Duración de la ventana en segundos.</summary>
    public int WindowSeconds { get; set; } = 10;

    /// <summary>
    /// 0 = fallo rápido (429) sin acumular cola en RAM bajo picos de 80,000 peticiones.
    /// </summary>
    public int QueueLimit { get; set; } = 0;
}
