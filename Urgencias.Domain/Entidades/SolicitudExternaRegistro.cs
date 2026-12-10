using Urgencias.Domain.Enums;

namespace Urgencias.Domain.Entidades;

/// <summary>
/// Pieza común (colección MongoDB "solicitudes_externas") compartida por Quirófano,
/// Banco de Sangre, Farmacia y demás módulos externos.
///
/// Regla de idempotencia:
/// Cada envío se persiste ANTES de llamar al módulo externo con su UidOrigen (Guid).
/// Si hay fallo de red o timeout, el reintento reutiliza exactamente el mismo UidOrigen.
/// </summary>
public sealed class SolicitudExternaRegistro
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string ModuloOrigen { get; init; } = "URG";
    public DepartamentoExterno Modulo { get; init; }
    public Guid UidOrigen { get; init; } = Guid.NewGuid();
    public Guid? PacienteUuid { get; init; }
    public string? FolioIngreso { get; init; }
    public Guid? UidTriage { get; init; }
    public string? FolioOriginal { get; init; }
    public string? FolioExterno { get; set; }
    public EstadoSolicitudExternaRegistro Estado { get; set; } = EstadoSolicitudExternaRegistro.Pendiente;
    public string? EstadoExternoOriginal { get; set; }
    public int Intentos { get; set; }
    public string? UltimoError { get; set; }
    public DateTimeOffset FechaCreacionUtc { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? FechaUltimoIntentoUtc { get; set; }
    public DateTimeOffset? FechaUltimaConsultaUtc { get; set; }
}
