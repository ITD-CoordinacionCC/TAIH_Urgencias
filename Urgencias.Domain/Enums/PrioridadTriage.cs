namespace Urgencias.Domain.Enums;

/// <summary>
/// Niveles de prioridad de triage (ordenados del más grave al menos grave).
/// Alineado con el tablero de espera de Persona C.
/// </summary>
public enum PrioridadTriage
{
    Rojo = 1,
    Naranja = 2,
    Amarillo = 3,
    Verde = 4,
    Azul = 5
}
