using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Triage.ConsultarTableroEspera;

/// <summary>
/// CU10: Consultar tablero de espera.
/// Lee desde nodos secundarios (SecondaryPreferred), ordena por gravedad (Rojo -> Azul)
/// y, a igual prioridad, por mayor tiempo de espera. Permite filtrar por estado.
/// </summary>
[AutorizarRoles(RolesUrgencias.Recepcionista, RolesUrgencias.Enfermeria, RolesUrgencias.Medico)]
public sealed record ConsultarTableroEsperaQuery(EstadoIngresoUrgencias? Estado = null)
    : IQuery<Resultado<IReadOnlyList<PacienteTableroDto>>>;

public sealed record PacienteTableroDto(
    string Folio,
    Guid PacienteUuid,
    string NombrePaciente,
    bool EsNoIdentificado,
    PrioridadTriage? Prioridad,
    Guid? UidTriageActual,
    bool AlertaRojaActiva,
    string MotivoConsulta,
    string? ConsultorioAsignado,
    string? MedicoAsignado,
    EstadoIngresoUrgencias Estado,
    string EstadoDescripcion,
    DateTimeOffset HoraLlegadaUtc,
    int MinutosEspera);
