using System.Diagnostics;
using MediatR;
using Microsoft.Extensions.Logging;
using Urgencias.Application.Comun.Seguridad;

namespace Urgencias.Application.Comun.Behaviors;

/// <summary>
/// Pipeline Behavior 1: Registro estructurado de actividad (auditoría técnica).
/// Registra quién ejecutó qué Command/Query y cuánto tardó, sin exponer datos clínicos sensibles.
/// </summary>
public sealed class LoggingBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private static readonly string NombreOperacion = typeof(TRequest).Name;
    private static readonly string TipoOperacion = DeterminarTipoOperacion();

    private readonly ILogger<LoggingBehavior<TRequest, TResponse>> _logger;
    private readonly IUsuarioActual _usuarioActual;

    public LoggingBehavior(
        ILogger<LoggingBehavior<TRequest, TResponse>> logger,
        IUsuarioActual usuarioActual)
    {
        _logger = logger;
        _usuarioActual = usuarioActual;
    }

    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        var cronometro = Stopwatch.StartNew();
        var usuarioId = _usuarioActual.EstaAutenticado ? _usuarioActual.UsuarioId : "anonimo";
        var rol = _usuarioActual.EstaAutenticado ? (_usuarioActual.Rol ?? "sin-rol") : "anonimo";

        _logger.LogInformation(
            "Iniciando {TipoOperacion} {Operacion} | Usuario={UsuarioId} | Rol={Rol}",
            TipoOperacion, NombreOperacion, usuarioId, rol);

        try
        {
            var respuesta = await next();
            cronometro.Stop();

            _logger.LogInformation(
                "Finalizado {TipoOperacion} {Operacion} | Usuario={UsuarioId} | DuracionMs={DuracionMs}",
                TipoOperacion, NombreOperacion, usuarioId, cronometro.ElapsedMilliseconds);

            return respuesta;
        }
        catch (Exception ex) when (RegistrarErrorYPropagar(ex, cronometro, usuarioId, rol))
        {
            throw;
        }
    }

    private bool RegistrarErrorYPropagar(Exception ex, Stopwatch cronometro, string usuarioId, string rol)
    {
        cronometro.Stop();

        _logger.LogWarning(
            ex,
            "Error en {TipoOperacion} {Operacion} | Usuario={UsuarioId} | Rol={Rol} | DuracionMs={DuracionMs}",
            TipoOperacion, NombreOperacion, usuarioId, rol, cronometro.ElapsedMilliseconds);

        return false;
    }

    private static string DeterminarTipoOperacion()
    {
        var interfaces = typeof(TRequest).GetInterfaces();
        if (interfaces.Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(ICommand<>)))
        {
            return "Command";
        }

        if (interfaces.Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IQuery<>)))
        {
            return "Query";
        }

        return "Request";
    }
}
