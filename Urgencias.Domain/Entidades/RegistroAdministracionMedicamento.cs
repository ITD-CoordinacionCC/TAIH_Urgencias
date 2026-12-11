using Urgencias.Domain.Enums;

namespace Urgencias.Domain.Entidades;

/// <summary>
/// Medicamento que Enfermería le administró al paciente (CU20): qué, cuánto, por qué vía y a qué hora.
/// Mientras no exista el catálogo de Farmacia, el medicamento va como texto y la clave del Cuadro Básico es opcional.
/// </summary>
public sealed class RegistroAdministracionMedicamento
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Medicamento { get; init; } = string.Empty;
    public string? ClaveCuadroBasico { get; init; }
    public decimal Dosis { get; init; }
    public UnidadDosis Unidad { get; init; }
    public ViaAdministracion Via { get; init; }
    public DateTimeOffset HoraAdministracionUtc { get; init; }
    public string? Observaciones { get; init; }
    public string RegistradoPor { get; init; } = string.Empty;
    public string RolRegistro { get; init; } = string.Empty;
    public Guid? PersonalUuid { get; init; }
    public DateTimeOffset FechaRegistroUtc { get; init; } = DateTimeOffset.UtcNow;
}
