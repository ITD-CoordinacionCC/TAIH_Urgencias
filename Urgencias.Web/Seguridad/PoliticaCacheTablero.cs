using Microsoft.AspNetCore.OutputCaching;

namespace Urgencias.Web.Seguridad;

/// <summary>
/// Política de caché de salida corta (3 segundos) para el tablero de espera (CU10).
/// Se coloca DESPUÉS de UseAuthorization() para que usuarios no autenticados o bloqueados
/// nunca lean del caché, mientras que el personal autorizado comparte la vista durante 3s
/// reduciendo drásticamente la carga sobre MongoDB bajo picos de 80,000 peticiones.
/// </summary>
public sealed class PoliticaCacheTablero : IOutputCachePolicy
{
    public const string Nombre = "tablero-espera";

    public ValueTask CacheRequestAsync(OutputCacheContext context, CancellationToken cancellation)
    {
        var esGet = HttpMethods.IsGet(context.HttpContext.Request.Method);
        var autorizado = context.HttpContext.User.Identity?.IsAuthenticated == true;

        context.EnableOutputCaching = esGet && autorizado;
        context.AllowCacheLookup = esGet && autorizado;
        context.AllowCacheStorage = esGet && autorizado;
        context.AllowLocking = true;

        context.ResponseExpirationTimeSpan = TimeSpan.FromSeconds(3);
        context.CacheVaryByRules.QueryKeys = "estado";

        return ValueTask.CompletedTask;
    }

    public ValueTask ServeFromCacheAsync(OutputCacheContext context, CancellationToken cancellation) =>
        ValueTask.CompletedTask;

    public ValueTask ServeResponseAsync(OutputCacheContext context, CancellationToken cancellation)
    {
        // Solo cachear respuestas 200 OK.
        if (context.HttpContext.Response.StatusCode != StatusCodes.Status200OK)
        {
            context.AllowCacheStorage = false;
        }

        return ValueTask.CompletedTask;
    }
}
