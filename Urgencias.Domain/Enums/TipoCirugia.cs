namespace Urgencias.Domain.Enums;

/// <summary>
/// Tipo de cirugía que Urgencias puede solicitar a Quirófano (contrato URG-QX, CU24).
/// En el JSON viaja como "URGENTE" o "EMERGENCIA".
/// </summary>
public enum TipoCirugia
{
    Urgente = 1,
    Emergencia = 2
}
