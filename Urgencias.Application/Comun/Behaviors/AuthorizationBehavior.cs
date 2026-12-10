using System.Reflection;
using MediatR;
using Urgencias.Application.Comun.Excepciones;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;

namespace Urgencias.Application.Comun.Behaviors;

/// <summary>
/// Pipeline Behavior 2: Autorización por rol con política de rechazo por defecto (deny-by-default).
/// - Si un Command/Query no declara [AutorizarRoles], se bloquea con 403.
/// - Si el usuario no está autenticado, lanza 401.
/// - Si el rol no pertenece al catálogo de Urgencias (por ejemplo, Administrador), lanza 403.
/// - Si el rol no está permitido para el caso de uso específico, lanza 403.
/// </summary>
public sealed class AuthorizationBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    // Se calcula una sola vez por tipo de Request para evitar reflexión en cada petición (rendimiento bajo carga).
    private static readonly string[] RolesPermitidos =
        typeof(TRequest).GetCustomAttribute<AutorizarRolesAttribute>(inherit: true)?.Roles.ToArray()
        ?? Array.Empty<string>();

    private readonly IUsuarioActual _usuarioActual;

    public AuthorizationBehavior(IUsuarioActual usuarioActual)
    {
        _usuarioActual = usuarioActual;
    }

    public Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        if (!_usuarioActual.EstaAutenticado)
        {
            throw new NoAutenticadoException();
        }

        // Deny-by-default: ningún Command o Query sin roles explícitos puede ejecutarse.
        if (RolesPermitidos.Length == 0)
        {
            throw new AccesoDenegadoException(
                $"La operación '{typeof(TRequest).Name}' no tiene roles autorizados configurados.");
        }

        // Rechaza explícitamente roles fuera del módulo (incluyendo 'Administrador').
        if (!RolesUrgencias.EsRolValido(_usuarioActual.Rol))
        {
            throw new AccesoDenegadoException(
                "El rol del usuario no está autorizado para operar en el módulo de Urgencias.");
        }

        var tienePermiso = RolesPermitidos.Any(rol => _usuarioActual.TieneRol(rol));
        if (!tienePermiso)
        {
            throw new AccesoDenegadoException(
                "Su rol no cuenta con permisos para ejecutar esta operación.");
        }

        return next();
    }
}
