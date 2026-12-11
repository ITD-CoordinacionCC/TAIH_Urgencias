using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;

namespace Urgencias.Application.CasosUso.Atencion.RegistrarNotaEvolucion;

/// <summary>
/// CU27: Registrar nota de evolución (NOM-004-SSA3-2012, 7.2).
/// El médico captura la evolución, el plan y el pronóstico; el sistema agrega la fecha y hora,
/// los últimos signos vitales y los diagnósticos vigentes. Requiere la nota inicial (CU12):
/// la evolución se escribe sobre lo que ya se documentó.
/// </summary>
[AutorizarRoles(RolesUrgencias.Medico)]
public sealed record RegistrarNotaEvolucionCommand(
    string Folio,
    string Evolucion,
    string PlanTratamiento,
    string Pronostico,
    string? ResultadosEstudios = null)
    : ICommand<Resultado<RegistrarNotaEvolucionResponse>>;

public sealed record RegistrarNotaEvolucionResponse(
    Guid NotaId,
    string Folio,
    int TotalNotasEvolucion,
    IReadOnlyList<string> DiagnosticosCie10,
    bool IncluyeSignosVitales,
    DateTimeOffset FechaRegistroUtc);
