using Urgencias.Domain.Comun;
using Urgencias.Domain.Enums;

namespace Urgencias.Domain.Entidades;

/// <summary>
/// Requisición de insumos a Almacén (CU21), en la colección "requisiciones_insumos".
/// Almacén trabaja por área y no por paciente; FolioIngreso es opcional (cuando el insumo es para un paciente).
/// </summary>
public sealed class RequisicionInsumos
{
    /// <summary>Nuestro borradorId: se genera una vez y se reutiliza al reintentar.</summary>
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>Folio de Almacén. Null mientras la requisición esté PENDIENTE_ENVIO.</summary>
    public string? FolioAlmacen { get; set; }

    public string? FolioIngreso { get; init; }
    public PrioridadInsumos Prioridad { get; init; }
    public List<PartidaRequisicion> Partidas { get; init; } = [];

    /// <summary>Estado tal cual lo reporta Almacén (SOLICITADA, SURTIDA_PARCIAL, ...) o PENDIENTE_ENVIO.</summary>
    public string EstadoAlmacen { get; set; } = CodigosAlmacen.EstadoPendienteEnvio;

    /// <summary>Folios de salida (comprobantes) que informó Almacén en el seguimiento.</summary>
    public List<string> Comprobantes { get; init; } = [];

    public List<RecepcionInsumos> Recepciones { get; init; } = [];

    public string SolicitadoPor { get; init; } = string.Empty;
    public string RolSolicitante { get; init; } = string.Empty;
    public Guid? PersonalUuid { get; init; }
    public DateTimeOffset FechaSolicitudUtc { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? FechaUltimaConsultaUtc { get; set; }
}
