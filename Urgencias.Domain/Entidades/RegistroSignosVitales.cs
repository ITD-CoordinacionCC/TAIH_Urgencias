namespace Urgencias.Domain.Entidades;

/// <summary>
/// Registro de signos vitales tomados en Triage o seguimiento (CU07).
/// </summary>
public sealed class RegistroSignosVitales
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public int PresionSistolicaMmHg { get; init; }
    public int PresionDiastolicaMmHg { get; init; }
    public int FrecuenciaCardiacaLpm { get; init; }
    public int FrecuenciaRespiratoriaRpm { get; init; }
    public decimal TemperaturaCelsius { get; init; }
    public int SaturacionOxigenoPorcentaje { get; init; }
    public int? GlucosaMgDl { get; init; }
    public int EscalaDolorEva { get; init; }
    public int EscalaGlasgow { get; init; }
    public string? Observaciones { get; init; }
    public string RegistradoPor { get; init; } = string.Empty;
    public DateTimeOffset FechaRegistroUtc { get; init; } = DateTimeOffset.UtcNow;
}
