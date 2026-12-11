namespace Urgencias.Domain.Entidades;

/// <summary>
/// Nota de evolución (CU27), con el contenido de la NOM-004-SSA3-2012 (7.2): evolución y actualización
/// del cuadro clínico, signos vitales, resultados relevantes de estudios, diagnósticos, pronóstico y
/// tratamiento e indicaciones. Puede haber varias por ingreso; ninguna se modifica (las correcciones van
/// en una nota nueva).
/// </summary>
public sealed class NotaEvolucion
{
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>Evolución y actualización del cuadro clínico desde la nota anterior.</summary>
    public string Evolucion { get; init; } = string.Empty;

    /// <summary>Copia de los últimos signos vitales al momento de la nota (null si no hay).</summary>
    public RegistroSignosVitales? SignosVitales { get; init; }

    public string? ResultadosEstudios { get; init; }

    /// <summary>Copia de los diagnósticos vigentes (CU13) al momento de la nota.</summary>
    public List<RegistroDiagnostico> Diagnosticos { get; init; } = [];

    public string PlanTratamiento { get; init; } = string.Empty;
    public string Pronostico { get; init; } = string.Empty;
    public string RegistradoPor { get; init; } = string.Empty;
    public string MedicoNombre { get; init; } = string.Empty;

    /// <summary>UUID del médico (claim "personalUuid" del token), según CONTRATO-HOSPITAL.md.</summary>
    public Guid? PersonalUuid { get; init; }

    public DateTimeOffset FechaRegistroUtc { get; init; } = DateTimeOffset.UtcNow;
}
