namespace Urgencias.Domain.Entidades;

/// <summary>
/// Nota inicial de urgencias (CU12), con el contenido mínimo de la NOM-004-SSA3-2012 (7.1):
/// fecha y hora, signos vitales, motivo de la atención, resumen del interrogatorio, exploración física,
/// estado mental, resultados de estudios, diagnósticos, tratamiento y pronóstico.
/// Una vez registrada no se modifica (NOM-004: sin tachaduras ni enmendaduras); las correcciones
/// van en notas de evolución.
/// </summary>
public sealed class NotaInicialUrgencias
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string MotivoAtencion { get; init; } = string.Empty;

    /// <summary>Copia de los últimos signos vitales registrados al momento de la nota.</summary>
    public RegistroSignosVitales? SignosVitales { get; init; }

    public string ResumenInterrogatorio { get; init; } = string.Empty;
    public string ExploracionFisica { get; init; } = string.Empty;
    public string? EstadoMental { get; init; }
    public string? ResultadosEstudios { get; init; }

    /// <summary>
    /// Copia de los diagnósticos (CU13) al momento de la nota, con el formato que pide Expediente:
    /// codigoCie10, descripcion, tipo (PRINCIPAL o SECUNDARIO) y certeza (PRESUNTIVO o DEFINITIVO).
    /// </summary>
    public List<RegistroDiagnostico> Diagnosticos { get; init; } = [];

    public string PlanTratamiento { get; init; } = string.Empty;
    public string Pronostico { get; init; } = string.Empty;
    public string RegistradoPor { get; init; } = string.Empty;
    public string MedicoNombre { get; init; } = string.Empty;

    /// <summary>UUID del médico (claim "personalUuid" del token), según CONTRATO-HOSPITAL.md.</summary>
    public Guid? PersonalUuid { get; init; }

    public DateTimeOffset FechaRegistroUtc { get; init; } = DateTimeOffset.UtcNow;
}
