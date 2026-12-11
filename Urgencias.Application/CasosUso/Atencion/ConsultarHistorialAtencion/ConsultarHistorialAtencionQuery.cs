using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Atencion.ConsultarHistorialAtencion;

/// <summary>
/// CU28: Consultar el historial de atención de un folio, como línea de tiempo:
/// llegada, signos vitales, triage, valoración, diagnósticos, notas, maniobras, procedimientos y sangre.
/// Funciona también con folios ya egresados. Lee de un nodo secundario (CQRS).
/// </summary>
[AutorizarRoles(RolesUrgencias.Medico, RolesUrgencias.Enfermeria)]
public sealed record ConsultarHistorialAtencionQuery(string Folio)
    : IQuery<Resultado<HistorialAtencionDto>>;

public sealed record HistorialAtencionDto(
    string Folio,
    Guid PacienteUuid,
    string NombrePaciente,
    bool EsNoIdentificado,
    int? EdadPacienteAnios,
    string MotivoConsulta,
    EstadoIngresoUrgencias Estado,
    PrioridadTriage? PrioridadActual,
    string? ConsultorioAsignado,
    string? MedicoAsignado,
    DateTimeOffset HoraLlegadaUtc,
    IReadOnlyList<EventoHistorialDto> Eventos);

/// <summary>Un renglón de la línea de tiempo. Tipo sirve para el ícono o color en el front.</summary>
public sealed record EventoHistorialDto(
    DateTimeOffset FechaUtc,
    string Tipo,
    string Titulo,
    string? Detalle,
    string? Autor);
