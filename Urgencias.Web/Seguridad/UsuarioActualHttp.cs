using System.Security.Claims;
using Urgencias.Application.Comun.Seguridad;

namespace Urgencias.Web.Seguridad;

/// <summary>
/// Extrae la identidad del HttpContext respetando CONTRATO-HOSPITAL.md (MapInboundClaims = false):
/// - sub / NameIdentifier -> UsuarioId
/// - personalUuid -> PersonalUuid (UUID del médico/personal)
/// - rol -> Rol (URG_RECEPCIONISTA, URG_ENFERMERIA, URG_MEDICO, SERVICIO)
/// - modulo -> Modulo (ej. "CE" para Consulta Externa)
/// </summary>
public sealed class UsuarioActualHttp : IUsuarioActual
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public UsuarioActualHttp(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    private ClaimsPrincipal? Principal => _httpContextAccessor.HttpContext?.User;

    public bool EstaAutenticado => Principal?.Identity?.IsAuthenticated == true;

    public string UsuarioId =>
        Principal?.FindFirst("sub")?.Value
        ?? Principal?.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? string.Empty;

    public Guid? PersonalUuid =>
        Guid.TryParse(Principal?.FindFirst("personalUuid")?.Value, out var guid)
            ? guid
            : null;

    public string Nombre =>
        Principal?.FindFirst("nombre")?.Value
        ?? Principal?.FindFirst("name")?.Value
        ?? Principal?.FindFirstValue(ClaimTypes.Name)
        ?? string.Empty;

    public string? Rol =>
        Principal is not null
            ? PoliticasSeguridad.ExtraerRoles(Principal).FirstOrDefault()
            : null;

    public string? Modulo =>
        Principal is not null ? PoliticasSeguridad.ExtraerModulo(Principal) : null;

    public bool TieneRol(string rol) =>
        Principal is not null
        && PoliticasSeguridad.TieneAlgunRolPermitido(Principal, rol);
}
