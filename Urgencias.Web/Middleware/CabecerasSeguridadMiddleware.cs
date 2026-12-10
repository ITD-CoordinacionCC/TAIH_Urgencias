namespace Urgencias.Web.Middleware;

/// <summary>
/// Agrega cabeceras defensivas básicas en todas las respuestas HTTP
/// (complementa la futura Content-Security-Policy de Persona C sin romper Bootstrap).
/// </summary>
public sealed class CabecerasSeguridadMiddleware
{
    private readonly RequestDelegate _next;

    public CabecerasSeguridadMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers.TryAdd("X-Content-Type-Options", "nosniff");
            headers.TryAdd("X-Frame-Options", "DENY");
            headers.TryAdd("Referrer-Policy", "no-referrer");
            headers.Remove("X-Powered-By");
            return Task.CompletedTask;
        });

        return _next(context);
    }
}
