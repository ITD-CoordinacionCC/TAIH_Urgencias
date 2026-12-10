using MongoDB.Driver;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;

namespace Urgencias.Infrastructure.Persistencia.Repositorios;

/// <summary>
/// Repositorio MongoDB de notificaciones enviadas a Trabajo Social (CU06).
/// </summary>
public sealed class NotificacionTrabajoSocialRepositorio : INotificacionTrabajoSocialRepositorio
{
    private const string NombreColeccion = "notificaciones_trabajo_social";

    private readonly IMongoCollection<NotificacionTrabajoSocial> _coleccionEscritura;
    private readonly IMongoCollection<NotificacionTrabajoSocial> _coleccionLectura;

    public NotificacionTrabajoSocialRepositorio(UrgenciasMongoContext context)
    {
        _coleccionEscritura = context.ObtenerColeccionEscritura<NotificacionTrabajoSocial>(NombreColeccion);
        _coleccionLectura = context.ObtenerColeccionLectura<NotificacionTrabajoSocial>(NombreColeccion);
    }

    public Task GuardarAsync(NotificacionTrabajoSocial notificacion, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notificacion);
        return _coleccionEscritura.InsertOneAsync(notificacion, cancellationToken: cancellationToken);
    }

    public async Task<IReadOnlyList<NotificacionTrabajoSocial>> ObtenerPorPacienteAsync(
        Guid pacienteUuid,
        CancellationToken cancellationToken = default)
    {
        var filtro = Builders<NotificacionTrabajoSocial>.Filter.Eq(n => n.PacienteUuid, pacienteUuid);
        var orden = Builders<NotificacionTrabajoSocial>.Sort.Descending(n => n.FechaEnvioUtc);

        return await _coleccionLectura
            .Find(filtro)
            .Sort(orden)
            .ToListAsync(cancellationToken);
    }
}
