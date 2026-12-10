using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Recepcion.ValidarDerechohabiencia;

/// <summary>
/// CU02 (EJEMPLO DE COMMAND): Validar derechohabiencia ante Trabajo Social usando el UUID del paciente.
/// - Si es Vigente: guarda el resultado en MongoDB (Primario) y autoriza continuar al ingreso (CU03).
/// - Si es Vencido o NoRegistrado: guarda el rechazo en MongoDB (Primario) y lanza CU06 para informar
///   a Trabajo Social con el motivo del rechazo.
/// </summary>
[AutorizarRoles(RolesUrgencias.Recepcionista, RolesUrgencias.Sistema)]
public sealed record ValidarDerechohabienciaCommand(
    Guid PacienteUuid,
    string? ObservacionesMotivoRechazo = null)
    : ICommand<Resultado<ValidarDerechohabienciaResponse>>;

public sealed record ValidarDerechohabienciaResponse(
    Guid ValidacionId,
    Guid PacienteUuid,
    EstadoDerechohabiencia Estado,
    bool IngresoPermitido,
    string? TipoDerechohabiente,
    string? MotivoRechazo,
    string? FolioNotificacionTrabajoSocial,
    DateTimeOffset FechaValidacionUtc);
