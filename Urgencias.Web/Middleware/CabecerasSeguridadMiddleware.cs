namespace Urgencias.Web.Middleware;

/// <summary>
/// Agrega cabeceras defensivas básicas en todas las respuestas HTTP
/// (incluye la Content-Security-Policy del front de Persona C).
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
            // Content-Security-Policy (Persona C): solo recursos propios, sin scripts ni estilos en línea.
            // Bloquea XSS aunque algún texto llegara a colarse sin codificar. Bootstrap funciona porque es local.
            headers.TryAdd(
                "Content-Security-Policy",
                "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; font-src 'self'; " +
                "connect-src 'self'; form-action 'self'; frame-ancestors 'none'; base-uri 'self'; object-src 'none'");
            headers.Remove("X-Powered-By");
            return Task.CompletedTask;
        });

        return _next(context);
    }
}
