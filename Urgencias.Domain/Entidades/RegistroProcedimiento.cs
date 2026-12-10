using Urgencias.Domain.Enums;

namespace Urgencias.Domain.Entidades;

/// <summary>
/// Procedimiento médico realizado al paciente (CU17).
/// </summary>
public sealed class RegistroProcedimiento
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public TipoProcedimiento Tipo { get; init; }

    /// <summary>Obligatoria cuando el tipo es "Otro".</summary>
    public string? Descripcion { get; init; }

    public string? RegionAnatomica { get; init; }
    public string? Observaciones { get; init; }
    public string RegistradoPor { get; init; } = string.Empty;
    public string RolRegistro { get; init; } = string.Empty;
    public Guid? PersonalUuid { get; init; }
    public DateTimeOffset FechaRegistroUtc { get; init; } = DateTimeOffset.UtcNow;
}
