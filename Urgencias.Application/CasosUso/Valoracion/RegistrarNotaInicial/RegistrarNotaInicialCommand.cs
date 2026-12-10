using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;

namespace Urgencias.Application.CasosUso.Valoracion.RegistrarNotaInicial;

/// <summary>
/// CU12: Registrar nota inicial de urgencias (NOM-004-SSA3-2012, 7.1).
/// El médico captura interrogatorio, exploración, tratamiento y pronóstico; el sistema agrega
/// la fecha y hora, el motivo de la atención, los últimos signos vitales y los diagnósticos CIE-10.
/// </summary>
[AutorizarRoles(RolesUrgencias.Medico)]
public sealed record RegistrarNotaInicialCommand(
    string Folio,
    string ResumenInterrogatorio,
    string ExploracionFisica,
    string PlanTratamiento,
    string Pronostico,
    string? EstadoMental = null,
    string? ResultadosEstudios = null)
    : ICommand<Resultado<RegistrarNotaInicialResponse>>;

public sealed record RegistrarNotaInicialResponse(
    Guid NotaId,
    string Folio,
    string MotivoAtencion,
    IReadOnlyList<string> DiagnosticosCie10,
    bool IncluyeSignosVitales,
    DateTimeOffset FechaRegistroUtc);
