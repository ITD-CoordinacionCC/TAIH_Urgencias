using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Options;
using Urgencias.Web.Comun;
using Urgencias.Web.Seguridad;

namespace Urgencias.Web.Middleware;

/// <summary>
/// Protege la API contra cuerpos excesivamente grandes (DoS por agotamiento de memoria).
/// Valida tanto Content-Length como el límite del servidor (Kestrel) devolviendo HTTP 413.
/// </summary>
public sealed class LimiteCuerpoApiMiddleware
{
    private static readonly JsonSerializerOptions JsonOpciones = new(JsonSerializerDefaults.Web);

    private readonly RequestDelegate _next;
    private readonly long _maxBytes;

    public LimiteCuerpoApiMiddleware(
        RequestDelegate next,
        IOptions<OpcionesSeguridadApi> opciones)
    {
        _next = next;
        _maxBytes = Math.Max(1024, opciones.Value.MaxRequestBodyBytes);
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            var maxSizeFeature = context.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (maxSizeFeature is { IsReadOnly: false })
            {
                maxSizeFeature.MaxRequestBodySize = _maxBytes;
            }

            if (context.Request.ContentLength.HasValue && context.Request.ContentLength.Value > _maxBytes)
            {
                await Responder413Async(context);
                return;
            }
        }

        try
        {
            await _next(context);
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == (int)HttpStatusCode.RequestEntityTooLarge &&
                                                 context.Request.Path.StartsWithSegments("/api"))
        {
            await Responder413Async(context);
        }
    }

    private async Task Responder413Async(HttpContext context)
    {
        if (context.Response.HasStarted)
        {
            return;
        }

        context.Response.StatusCode = (int)HttpStatusCode.RequestEntityTooLarge;
        context.Response.ContentType = "application/json";

        var respuesta = RespuestaErrorContrato.Unico(
            "CUERPO_DEMASIADO_GRANDE",
            $"El tamaño máximo permitido para peticiones a la API es de {_maxBytes} bytes.");

        await context.Response.WriteAsync(JsonSerializer.Serialize(respuesta, JsonOpciones));
    }
}
