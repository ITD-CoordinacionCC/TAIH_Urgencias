using System.Net;

namespace Urgencias.Application.ModulosExternos;

/// <summary>
/// Clasifica los errores de un módulo externo con la misma regla que CU24:
/// un 4xx de datos es un rechazo; red caída, timeout o 5xx es un fallo transitorio (queda PENDIENTE).
/// </summary>
public static class FallosModuloExterno
{
    public static bool EsRechazoDeDatos(Exception ex) =>
        ex is HttpRequestException { StatusCode: { } status } &&
        status is >= HttpStatusCode.BadRequest and < HttpStatusCode.InternalServerError
        and not HttpStatusCode.Unauthorized
        and not HttpStatusCode.RequestTimeout
        and not HttpStatusCode.TooManyRequests;

    public static bool EsFalloTransitorio(Exception ex, CancellationToken cancellationToken) =>
        !cancellationToken.IsCancellationRequested &&
        !EsRechazoDeDatos(ex) &&
        ex is HttpRequestException or TimeoutException or TaskCanceledException;
}
