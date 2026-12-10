using System.Security.Claims;
using Urgencias.Domain.Constantes;

namespace Urgencias.Web.Seguridad;

/// <summary>
/// Políticas de autorización y rate limiting alineadas a CONTRATO-HOSPITAL.md.
/// Con MapInboundClaims = false, el rol viaja en el claim "rol" y el módulo en "modulo".
/// </summary>
public static class PoliticasSeguridad
{
    public const string AccesoApiUrgencias = "AccesoApiUrgencias";
    public const string SoloRecepcionista = "SoloRecepcionista";
    public const string SoloEnfermeria = "SoloEnfermeria";
    public const string SoloMedico = "SoloMedico";
    public const string PersonalClinico = "PersonalClinico";
    public const string ConsultaExternaServicio = "ConsultaExternaServicio";
    public const string ConsultaReferenciaExterna = "ConsultaReferenciaExterna";

    public const string RateLimitApiGeneral = "api-general";

    private static readonly string[] RolesProhibidos =
        ["Administrador", "Admin", "SuperAdmin", "URG_ADMIN", "HOSPITAL_ADMIN"];

    /// <summary>
    /// Verifica que el usuario tenga al menos un rol válido del módulo de Urgencias
    /// y que NO posea un rol de administrador.
    /// </summary>
    public static bool TieneAccesoPermitidoEnUrgencias(ClaimsPrincipal user)
    {
        if (user.Identity?.IsAuthenticated != true)
        {
            return false;
        }

        var roles = ExtraerRoles(user);
        if (roles.Count == 0)
        {
            return false;
        }

        if (roles.Any(r => RolesProhibidos.Contains(r, StringComparer.OrdinalIgnoreCase)))
        {
            return false;
        }

        return roles.Any(RolesUrgencias.EsRolValido);
    }

    public static bool TieneAlgunRolPermitido(ClaimsPrincipal user, params string[] rolesRequeridos)
    {
        if (!TieneAccesoPermitidoEnUrgencias(user))
        {
            return false;
        }

        var roles = ExtraerRoles(user);
        return roles.Any(r => rolesRequeridos.Contains(r, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Valida token de servicio proveniente de Consulta Externa:
    /// rol == "SERVICIO" y claim "modulo" == "CE".
    /// </summary>
    public static bool EsServicioDeConsultaExterna(ClaimsPrincipal user)
    {
        if (!TieneAlgunRolPermitido(user, RolesUrgencias.Servicio))
        {
            return false;
        }

        var modulo = ExtraerModulo(user);
        return string.Equals(modulo, RolesUrgencias.CodigoModuloConsultaExterna, StringComparison.OrdinalIgnoreCase);
    }

    public static IReadOnlyList<string> ExtraerRoles(ClaimsPrincipal user) =>
        user.Claims
            .Where(c =>
                string.Equals(c.Type, "rol", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(c.Type, "role", StringComparison.OrdinalIgnoreCase) ||
                c.Type == ClaimTypes.Role)
            .Select(c => c.Value)
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    public static string? ExtraerModulo(ClaimsPrincipal user) =>
        user.FindFirst("modulo")?.Value;
}
