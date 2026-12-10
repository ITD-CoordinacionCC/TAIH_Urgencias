using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Valoracion.RegistrarDiagnostico;

/// <summary>
/// CU13: Registrar diagnóstico con código CIE-10 (presuntivo o definitivo).
/// El código se guarda en un campo aparte de la descripción porque Quirófano lo pide así (CU24).
/// </summary>
[AutorizarRoles(RolesUrgencias.Medico)]
public sealed record RegistrarDiagnosticoCommand(
    string Folio,
    string CodigoCie10,
    TipoDiagnostico Tipo,
    string? Observaciones = null)
    : ICommand<Resultado<RegistrarDiagnosticoResponse>>;

public sealed record RegistrarDiagnosticoResponse(
    Guid DiagnosticoId,
    string Folio,
    string CodigoCie10,
    string DescripcionCie10,
    TipoDiagnostico Tipo,
    DateTimeOffset FechaRegistroUtc);