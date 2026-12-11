namespace Urgencias.Domain.Entidades;

/// <summary>
/// Recepción de una salida de Almacén (folio de salida): quién recibió, cuánto se aceptó y observaciones.
/// Se guarda primero en Urgencias; AcuseEnviado indica si Almacén ya recibió el acuse.
/// </summary>
public sealed class RecepcionInsumos
{
    public string FolioSalida { get; init; } = string.Empty;
    public string RecibidoPor { get; init; } = string.Empty;
    public string Rol { get; init; } = string.Empty;
    public Guid? PersonalUuid { get; init; }
    public List<PartidaRecibida> Partidas { get; init; } = [];
    public string? Observaciones { get; init; }
    public DateTimeOffset FechaRecepcionUtc { get; init; } = DateTimeOffset.UtcNow;
    public bool AcuseEnviado { get; set; }
}
