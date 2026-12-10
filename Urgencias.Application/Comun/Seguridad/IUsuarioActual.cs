namespace Urgencias.Application.Comun.Seguridad;

/// <summary>
/// Representa la identidad extraída del token JWT común (CONTRATO-HOSPITAL.md).
/// Con MapInboundClaims = false:
/// - Rol viene en claim "rol" (URG_RECEPCIONISTA, URG_ENFERMERIA, URG_MEDICO, SERVICIO).
/// - UUID del médico/personal viene en claim "personalUuid".
/// - Código de módulo emisor viene en claim "modulo" (p. ej. "CE" para Consulta Externa).
/// </summary>
public interface IUsuarioActual
{
    bool EstaAutenticado { get; }
    string UsuarioId { get; }
    Guid? PersonalUuid { get; }
    string Nombre { get; }
    string? Rol { get; }
    string? Modulo { get; }
    bool TieneRol(string rol);
}
