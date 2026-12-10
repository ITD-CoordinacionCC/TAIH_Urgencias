namespace Urgencias.Domain.Enums;

/// <summary>
/// Servicio de Piso Hospitalario al que Urgencias envía al paciente (CU25).
/// En el JSON viaja como "HOSPITALIZACION" o "TERAPIA_INTENSIVA".
/// [Suposición]: terapia intensiva forma parte de Piso Hospitalario (pendiente de confirmar).
/// </summary>
public enum ServicioDestinoPiso
{
    Hospitalizacion = 1,
    TerapiaIntensiva = 2
}
