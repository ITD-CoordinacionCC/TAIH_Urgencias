using Urgencias.Domain.Enums;

namespace Urgencias.Domain.Entidades;

/// <summary>
/// Registra el destino de traslado solicitado (Piso Hospitalario o Quirófano) para un ingreso.
/// Un ingreso solo puede solicitar uno de los dos destinos y una sola vez.
/// </summary>
public sealed class SolicitudTrasladoUrgencias
{
    public DepartamentoExterno Destino { get; init; }
    public Guid ClaveOrigen { get; init; }
    public string? FolioSolicitudExterna { get; set; }
    public string Estado { get; set; } = string.Empty;
    public bool Pendiente { get; set; }
    public string? SolicitadoPor { get; init; }
    public DateTimeOffset FechaSolicitudUtc { get; init; } = DateTimeOffset.UtcNow;
}
