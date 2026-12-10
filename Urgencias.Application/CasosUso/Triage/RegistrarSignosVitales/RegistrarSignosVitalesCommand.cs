using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;

namespace Urgencias.Application.CasosUso.Triage.RegistrarSignosVitales;

/// <summary>
/// CU07: Registrar signos vitales (presión arterial, frecuencias cardiaca y respiratoria,
/// temperatura, SpO2, glucosa, dolor EVA y escala de Glasgow), rechazando valores imposibles.
/// </summary>
[AutorizarRoles(RolesUrgencias.Enfermeria, RolesUrgencias.Medico)]
public sealed record RegistrarSignosVitalesCommand(
    string Folio,
    int PresionSistolicaMmHg,
    int PresionDiastolicaMmHg,
    int FrecuenciaCardiacaLpm,
    int FrecuenciaRespiratoriaRpm,
    decimal TemperaturaCelsius,
    int SaturacionOxigenoPorcentaje,
    int? GlucosaMgDl,
    int EscalaDolorEva,
    int EscalaGlasgow,
    string? Observaciones = null)
    : ICommand<Resultado<RegistrarSignosVitalesResponse>>;

public sealed record RegistrarSignosVitalesResponse(
    Guid RegistroSignosId,
    string Folio,
    int TotalRegistrosSignos,
    DateTimeOffset FechaRegistroUtc);
