namespace Urgencias.Domain.Enums;

/// <summary>
/// Forma de llegada del paciente al servicio de Urgencias (CU03/CU04).
/// </summary>
public enum FormaLlegada
{
    PropioPie = 1,
    Ambulancia = 2,
    TrasladoInterhospitalario = 3,
    PoliciaOProteccionCivil = 4,
    Otro = 5
}
