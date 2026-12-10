using Urgencias.Domain.Enums;

namespace Urgencias.Domain.Entidades;

/// <summary>
/// Maniobra de estabilización realizada al paciente (CU14).
/// </summary>
public sealed class RegistroManiobraEstabilizacion
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public TipoManiobraEstabilizacion Tipo { get; init; }
    public CodigoActivado CodigoActivado { get; init; } = CodigoActivado.Ninguno;
    public DateTimeOffset InicioUtc { get; init; }
    public DateTimeOffset? FinUtc { get; init; }
    public ResultadoManiobra Resultado { get; init; }
    public string? Observaciones { get; init; }
    public string RegistradoPor { get; init; } = string.Empty;
    public string RolRegistro { get; init; } = string.Empty;
    public Guid? PersonalUuid { get; init; }
    public DateTimeOffset FechaRegistroUtc { get; init; } = DateTimeOffset.UtcNow;
}
