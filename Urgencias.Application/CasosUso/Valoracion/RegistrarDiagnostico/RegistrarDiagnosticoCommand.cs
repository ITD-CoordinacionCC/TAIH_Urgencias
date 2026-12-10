using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Valoracion.RegistrarDiagnostico;

/// <summary>
/// CU13: Registrar diagnóstico con código CIE-10, tipo (principal o secundario) y certeza (presuntivo o definitivo).
/// El código se guarda en un campo aparte de la descripción porque Quirófano lo pide así (CU24).
/// </summary>
[AutorizarRoles(RolesUrgencias.Medico)]
public sealed record RegistrarDiagnosticoCommand(
    string Folio,
    string CodigoCie10,
    TipoDiagnostico Tipo,
    CertezaDiagnostico Certeza,
    string? Observaciones = null)
    : ICommand<Resultado<RegistrarDiagnosticoResponse>>;

public sealed record RegistrarDiagnosticoResponse(
    Guid DiagnosticoId,
    string Folio,
    string CodigoCie10,
    string DescripcionCie10,
    TipoDiagnostico Tipo,
    CertezaDiagnostico Certeza,
    DateTimeOffset FechaRegistroUtc);