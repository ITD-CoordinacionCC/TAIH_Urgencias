namespace Urgencias.Domain.Enums;

/// <summary>
/// Procedimientos médicos de urgencias (CU17). "Otro" exige describirlo.
/// </summary>
public enum TipoProcedimiento
{
    Curacion = 1,
    Sutura = 2,
    CanalizacionVenosa = 3,
    SondaVesical = 4,
    SondaNasogastrica = 5,
    Ferulizacion = 6,
    Otro = 7
}
