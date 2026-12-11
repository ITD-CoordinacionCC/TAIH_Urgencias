using Urgencias.Domain.Enums;

namespace Urgencias.Domain.Entidades;

/// <summary>
/// Carta de consentimiento informado para un procedimiento de Quirófano (CU16), con el contenido mínimo
/// de la NOM-004-SSA3-2012 numeral 10.1.1. La carta en papel se firma aparte; aquí se registra que se firmó.
/// Se queda en Urgencias: no viaja en la solicitud a Quirófano (CU24).
/// </summary>
public sealed class ConsentimientoInformado
{
    public Guid Id { get; init; } = Guid.NewGuid();

    // 10.1.1.1 a 10.1.1.4: institución, establecimiento, título, lugar y fecha
    public string Institucion { get; init; } = string.Empty;
    public string Establecimiento { get; init; } = string.Empty;
    public string Titulo { get; init; } = string.Empty;
    public DateTimeOffset FechaRegistroUtc { get; init; } = DateTimeOffset.UtcNow;

    // 10.1.1.5 a 10.1.1.7: acto autorizado, riesgos y beneficios, contingencias
    public string ClaveProcedimiento { get; init; } = string.Empty;
    public string ActoAutorizado { get; init; } = string.Empty;
    public string RiesgosYBeneficios { get; init; } = string.Empty;
    public bool AutorizaContingencias { get; init; }

    // 10.1.1.8: quién otorga
    public OtorganteConsentimiento Otorgante { get; init; }
    public string NombreOtorgante { get; init; } = string.Empty;
    public string? Parentesco { get; init; }
    public string? MotivoNoFirmaPaciente { get; init; }

    // 10.1.1.9: médico que informa (sale del token)
    public string RegistradoPor { get; init; } = string.Empty;
    public string NombreMedico { get; init; } = string.Empty;
    public Guid? PersonalUuid { get; init; }

    // 10.1.1.10: dos testigos
    public string Testigo1 { get; init; } = string.Empty;
    public string Testigo2 { get; init; } = string.Empty;

    public bool Aceptado { get; init; }
    public bool FirmadoEnPapel { get; init; }
}
