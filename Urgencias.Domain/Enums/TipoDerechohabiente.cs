namespace Urgencias.Domain.Enums;

/// <summary>
/// Tipo de derechohabiente ISSSTE registrado en el ingreso (CU03/CU04/CU05).
/// </summary>
public enum TipoDerechohabiente
{
    Trabajador = 1,
    Pensionado = 2,
    Familiar = 3,
    NoIdentificado = 4
}
