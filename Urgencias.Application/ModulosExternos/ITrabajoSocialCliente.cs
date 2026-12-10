using Urgencias.Application.ModulosExternos.Contratos;

namespace Urgencias.Application.ModulosExternos;

/// <summary>
/// Contrato hacia el módulo de Trabajo Social (equipo 4).
/// Urgencias solo consulta consultorios/médicos (CU01), valida derechohabiencia (CU02)
/// y envía notificaciones/informes de rechazo (CU06).
/// </summary>
public interface ITrabajoSocialCliente
{
    Task<IReadOnlyList<ConsultorioDisponibleDto>> ObtenerConsultoriosDisponiblesAsync(
        CancellationToken cancellationToken = default);

    Task<ResultadoDerechohabienciaExterno> ValidarDerechohabienciaAsync(
        Guid pacienteUuid,
        CancellationToken cancellationToken = default);

    Task<AcuseNotificacionTrabajoSocial> EnviarNotificacionAsync(
        SolicitudNotificacionTrabajoSocial solicitud,
        CancellationToken cancellationToken = default);
}
