using Urgencias.Domain.Enums;

namespace Urgencias.Domain.Entidades;

/// <summary>
/// Diagnóstico registrado durante la atención (CU13).
/// El código CIE-10 va en un campo aparte de su descripción porque Quirófano lo pide así en CU24.
/// Expediente Clínico lo recibe como { codigoCie10, descripcion, tipo, certeza }.
/// </summary>
public sealed class RegistroDiagnostico
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string CodigoCie10 { get; init; } = string.Empty;
    public string DescripcionCie10 { get; init; } = string.Empty;
    public TipoDiagnostico Tipo { get; init; }
    public CertezaDiagnostico Certeza { get; init; }
    public string? Observaciones { get; init; }
    public string RegistradoPor { get; init; } = string.Empty;

    /// <summary>UUID del médico (claim "personalUuid" del token), según CONTRATO-HOSPITAL.md.</summary>
    public Guid? PersonalUuid { get; init; }

    public DateTimeOffset FechaRegistroUtc { get; init; } = DateTimeOffset.UtcNow;
}