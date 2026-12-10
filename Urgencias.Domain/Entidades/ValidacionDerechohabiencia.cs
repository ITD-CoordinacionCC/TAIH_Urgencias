using Urgencias.Domain.Enums;

namespace Urgencias.Domain.Entidades;

/// <summary>
/// Registro persistido de cada validación de derechohabiencia (CU02),
/// incluyendo tanto los resultados vigentes como los rechazos.
/// </summary>
public sealed class ValidacionDerechohabiencia
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid PacienteUuid { get; init; }
    public EstadoDerechohabiencia Estado { get; init; }
    public bool IngresoPermitido => Estado == EstadoDerechohabiencia.Vigente;
    public string? TipoDerechohabiente { get; init; }
    public string? MotivoRechazo { get; init; }
    public string? FolioNotificacionTrabajoSocial { get; init; }
    public string ValidadoPor { get; init; } = string.Empty;
    public DateTimeOffset FechaValidacionUtc { get; init; } = DateTimeOffset.UtcNow;
}
