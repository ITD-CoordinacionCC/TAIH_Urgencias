using Urgencias.Domain.Entidades;

namespace Urgencias.Application.Repositorios;

/// <summary>
/// Persistencia local de notificaciones enviadas a Trabajo Social (CU06).
/// </summary>
public interface INotificacionTrabajoSocialRepositorio
{
    Task GuardarAsync(NotificacionTrabajoSocial notificacion, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<NotificacionTrabajoSocial>> ObtenerPorPacienteAsync(
        Guid pacienteUuid,
        CancellationToken cancellationToken = default);
}
