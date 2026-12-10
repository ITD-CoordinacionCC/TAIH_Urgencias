namespace Urgencias.Application.Comun.Seguridad;

/// <summary>
/// Declara qué roles pueden ejecutar un Command o Query de MediatR.
/// Política deny-by-default: si un Command o Query no lleva este atributo,
/// AuthorizationBehavior lo bloqueará automáticamente con 403.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
public sealed class AutorizarRolesAttribute : Attribute
{
    public AutorizarRolesAttribute(params string[] roles)
    {
        Roles = roles ?? Array.Empty<string>();
    }

    public IReadOnlyCollection<string> Roles { get; }
}
