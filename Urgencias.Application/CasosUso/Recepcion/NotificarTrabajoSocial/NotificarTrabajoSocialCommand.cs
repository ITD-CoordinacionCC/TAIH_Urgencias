using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Recepcion.NotificarTrabajoSocial;

/// <summary>
/// CU06: Notificar a Trabajo Social (informe de rechazo con motivo, paciente sin identificar,
/// sin responsable, vulnerable, defunción o caso médico-legal con aviso al Ministerio Público).
/// </summary>
[AutorizarRoles(
    RolesUrgencias.Recepcionista,
    RolesUrgencias.Enfermeria,
    RolesUrgencias.Medico,
    RolesUrgencias.Sistema)]
public sealed record NotificarTrabajoSocialCommand(
    TipoNotificacionTrabajoSocial Tipo,
    Guid? PacienteUuid,
    string? FolioIngreso,
    string Motivo,
    bool RequiereAvisoMinisterioPublico = false)
    : ICommand<Resultado<NotificarTrabajoSocialResponse>>;

public sealed record NotificarTrabajoSocialResponse(
    Guid NotificacionId,
    string FolioNotificacion,
    TipoNotificacionTrabajoSocial Tipo,
    bool RequiereAvisoMinisterioPublico,
    DateTimeOffset FechaEnvioUtc);
