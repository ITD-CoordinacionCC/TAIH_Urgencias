using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Triage.ClasificarPrioridad;

/// <summary>
/// CU08: Clasificar prioridad y reclasificar (un solo caso de uso).
/// Reglas confirmadas:
/// - Guarda historial completo de clasificaciones y reclasificaciones.
/// - Cada clasificación genera su propio UidTriage (Guid) porque Banco de Sangre lo solicita como uidTriage.
/// - Si la prioridad es Rojo: activa alerta roja y pasa automáticamente a sala de Reanimación.
/// </summary>
[AutorizarRoles(RolesUrgencias.Enfermeria, RolesUrgencias.Medico)]
public sealed record ClasificarPrioridadCommand(
    string Folio,
    PrioridadTriage Prioridad,
    string Justificacion)
    : ICommand<Resultado<ClasificarPrioridadResponse>>;

public sealed record ClasificarPrioridadResponse(
    string Folio,
    Guid UidTriage,
    PrioridadTriage Prioridad,
    PrioridadTriage? PrioridadAnterior,
    bool EsReclasificacion,
    bool AlertaRojaActiva,
    EstadoIngresoUrgencias Estado,
    string? ConsultorioAsignadoId,
    string? ConsultorioAsignadoNombre,
    string? MedicoAsignadoNombre,
    int TotalClasificaciones,
    DateTimeOffset FechaClasificacionUtc);
