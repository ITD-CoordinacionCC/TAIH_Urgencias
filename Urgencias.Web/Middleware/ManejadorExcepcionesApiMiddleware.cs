using System.Net;
using System.Text.Json;
using Urgencias.Application.Comun.Excepciones;
using Urgencias.Web.Comun;

namespace Urgencias.Web.Middleware;

/// <summary>
/// Traduce excepciones del pipeline de MediatR al formato oficial de errores
/// de CONTRATO-HOSPITAL.md: { "errors": [ { "code": "...", "detail": "..." } ] }.
/// </summary>
public sealed class ManejadorExcepcionesApiMiddleware
{
    private static readonly JsonSerializerOptions JsonOpciones = new(JsonSerializerDefaults.Web);

    private readonly RequestDelegate _next;
    private readonly ILogger<ManejadorExcepcionesApiMiddleware> _logger;

    public ManejadorExcepcionesApiMiddleware(
        RequestDelegate next,
        ILogger<ManejadorExcepcionesApiMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex) when (context.Request.Path.StartsWithSegments("/api"))
        {
            await ManejarExcepcionAsync(context, ex);
        }
    }

    private async Task ManejarExcepcionAsync(HttpContext context, Exception excepcion)
    {
        var (codigoEstado, respuesta) = excepcion switch
        {
            NoAutenticadoException authEx => (
                (int)HttpStatusCode.Unauthorized,
                RespuestaErrorContrato.Unico("NO_AUTENTICADO", authEx.Message)),

            AccesoDenegadoException forbiddenEx => (
                (int)HttpStatusCode.Forbidden,
                RespuestaErrorContrato.Unico("ACCESO_DENEGADO", forbiddenEx.Message)),

            ValidacionNegocioException validacionEx => (
                (int)HttpStatusCode.BadRequest,
                new RespuestaErrorContrato(
                    validacionEx.Errores
                        .SelectMany(kvp => kvp.Value.Select(msg =>
                            new ErrorContratoItem($"VALIDACION_{kvp.Key.ToUpperInvariant()}", msg)))
                        .ToList())),

            _ => (
                (int)HttpStatusCode.InternalServerError,
                RespuestaErrorContrato.Unico("ERROR_INTERNO", "Ocurrió un error inesperado al procesar la solicitud."))
        };

        if (codigoEstado == (int)HttpStatusCode.InternalServerError)
        {
            _logger.LogError(excepcion, "Error no controlado en la API de Urgencias.");
        }

        context.Response.StatusCode = codigoEstado;
        context.Response.ContentType = "application/json";

        await context.Response.WriteAsync(JsonSerializer.Serialize(respuesta, JsonOpciones));
    }
}
