namespace Urgencias.Domain.Enums;

/// <summary>
/// Servicio de Piso Hospitalario al que Urgencias envía al paciente (CU25).
/// En el JSON viaja como "HOSPITALIZACION" o "TERAPIA_INTENSIVA".
/// Piso confirmó que terapia intensiva es parte de su módulo.
/// </summary>
public enum ServicioDestinoPiso
{
    Hospitalizacion = 1,
    TerapiaIntensiva = 2
}
