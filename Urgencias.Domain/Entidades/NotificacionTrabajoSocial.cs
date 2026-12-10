using Urgencias.Domain.Enums;

namespace Urgencias.Domain.Entidades;

/// <summary>
/// Registro local de una notificación enviada a Trabajo Social (CU06).
/// </summary>
public sealed class NotificacionTrabajoSocial
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string FolioNotificacion { get; init; } = string.Empty;
    public TipoNotificacionTrabajoSocial Tipo { get; init; }
    public Guid? PacienteUuid { get; init; }
    public string? FolioIngreso { get; init; }
    public string Motivo { get; init; } = string.Empty;
    public bool RequiereAvisoMinisterioPublico { get; init; }
    public string EnviadoPor { get; init; } = string.Empty;
    public DateTimeOffset FechaEnvioUtc { get; init; } = DateTimeOffset.UtcNow;
}
