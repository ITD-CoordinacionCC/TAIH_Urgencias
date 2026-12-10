namespace Urgencias.Domain.Enums;

/// <summary>
/// Maniobras para mantener o recuperar las funciones vitales (CU14).
/// </summary>
public enum TipoManiobraEstabilizacion
{
    ReanimacionCardiopulmonar = 1,
    ManejoAvanzadoViaAerea = 2,
    ControlHemorragia = 3,
    Oxigenoterapia = 4,
    ReposicionLiquidos = 5,
    Desfibrilacion = 6,
    InmovilizacionCervical = 7
}
