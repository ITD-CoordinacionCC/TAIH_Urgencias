namespace Urgencias.Domain.Enums;

/// <summary>
/// Motivos por los que Urgencias notifica a Trabajo Social (CU06).
/// </summary>
public enum TipoNotificacionTrabajoSocial
{
    RechazoDerechohabiencia = 1,
    PacienteNoIdentificado = 2,
    PacienteSinResponsable = 3,
    PacienteVulnerable = 4,
    Defuncion = 5,
    CasoMedicoLegal = 6
}
