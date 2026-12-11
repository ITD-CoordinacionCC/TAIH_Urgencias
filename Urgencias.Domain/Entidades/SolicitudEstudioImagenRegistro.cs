using Urgencias.Domain.Comun;

namespace Urgencias.Domain.Entidades;

/// <summary>
/// Estudio de imagen que Urgencias pidió a Imagenología (CU22). Se guarda en el ingreso ANTES de enviarlo,
/// para que CU23 pueda consultar su estado. El Id es la ClaveOrigen que viaja a Imagenología.
/// </summary>
public sealed class SolicitudEstudioImagenRegistro
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Estudio { get; init; } = string.Empty;
    public string Prioridad { get; init; } = string.Empty;
    public string? Indicaciones { get; init; }

    public string? FolioImagenologia { get; set; }
    public string EstadoImagenologia { get; set; } = CodigosImagenologia.EstadoPendienteEnvio;

    /// <summary>Impresión del informe, o el motivo si se rechazó o canceló.</summary>
    public string? Resultado { get; set; }

    public string SolicitadoPor { get; init; } = string.Empty;
    public Guid? PersonalUuid { get; init; }
    public DateTimeOffset FechaSolicitudUtc { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? FechaUltimaConsultaUtc { get; set; }
}
