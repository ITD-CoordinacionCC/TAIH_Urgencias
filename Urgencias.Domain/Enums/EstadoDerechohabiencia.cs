namespace Urgencias.Domain.Enums;

/// <summary>
/// Resultado posible al validar la derechohabiencia de un paciente ante Trabajo Social (CU02).
/// </summary>
public enum EstadoDerechohabiencia
{
    Vigente = 1,
    Vencido = 2,
    NoRegistrado = 3
}
