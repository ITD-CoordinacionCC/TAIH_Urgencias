using Urgencias.Domain.Enums;

namespace Urgencias.Domain.Entidades;

/// <summary>
/// Registro individual en el historial de clasificaciones y reclasificaciones de triage (CU08).
/// Cada clasificación genera su propio UidTriage (Guid) porque Banco de Sangre lo solicita
/// como campo "uidTriage" al pedir hemoderivados (CU15).
/// </summary>
public sealed class RegistroClasificacionTriage
{
    public Guid UidTriage { get; init; } = Guid.NewGuid();
    public PrioridadTriage Prioridad { get; init; }
    public PrioridadTriage? PrioridadAnterior { get; init; }
    public bool EsReclasificacion => PrioridadAnterior.HasValue;
    public bool ActivoAlertaRoja { get; init; }
    public string Justificacion { get; init; } = string.Empty;
    public string ClasificadoPor { get; init; } = string.Empty;
    public DateTimeOffset FechaClasificacionUtc { get; init; } = DateTimeOffset.UtcNow;
}
