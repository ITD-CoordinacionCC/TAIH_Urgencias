using Urgencias.Domain.Comun;

namespace Urgencias.Domain.Entidades;

/// <summary>
/// Receta que el médico prescribe en Urgencias y se manda a Farmacia (CU19).
/// El Id es el UID de la receta: reenviarla con el mismo Id no la duplica.
/// </summary>
public sealed class RecetaUrgencias
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public List<PartidaReceta> Partidas { get; init; } = [];
    public string? Indicaciones { get; init; }

    // Respuesta de Farmacia
    public string? FolioFarmacia { get; set; }
    public string EstadoFarmacia { get; set; } = CodigosFarmacia.EstadoPendienteEnvio;
    public string? MensajeFarmacia { get; set; }
    public List<PartidaSurtida> Surtido { get; set; } = [];
    public DateTimeOffset? FechaUltimaActualizacionUtc { get; set; }

    // Revisión de alergias (CU18) al momento de prescribir
    public bool AlergiasVerificadas { get; init; }
    public List<string> AlergiasCoincidentes { get; init; } = [];
    public string? JustificacionAlergia { get; init; }

    public string PrescritoPor { get; init; } = string.Empty;
    public string RolRegistro { get; init; } = string.Empty;
    public Guid? PersonalUuid { get; init; }
    public DateTimeOffset FechaPrescripcionUtc { get; init; } = DateTimeOffset.UtcNow;
}
