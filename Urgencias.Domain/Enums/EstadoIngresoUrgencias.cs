namespace Urgencias.Domain.Enums;

/// <summary>
/// Estados del ciclo de vida de un ingreso en el módulo de Urgencias.
/// </summary>
public enum EstadoIngresoUrgencias
{
    EnEsperaDeTriage = 1,
    EnEsperaDeAtencion = 2,
    EnAtencion = 3,
    Egresado = 4
}
