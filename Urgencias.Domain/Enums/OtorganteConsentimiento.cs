namespace Urgencias.Domain.Enums;

/// <summary>
/// Quién otorga el consentimiento informado (CU16, NOM-004 10.1.1.8): el paciente si su estado lo permite;
/// si no, el familiar más cercano presente, el tutor o el representante legal.
/// </summary>
public enum OtorganteConsentimiento
{
    Paciente = 1,
    Familiar = 2,
    Tutor = 3,
    RepresentanteLegal = 4
}
