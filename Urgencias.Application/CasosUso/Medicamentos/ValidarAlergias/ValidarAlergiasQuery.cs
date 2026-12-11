using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;

namespace Urgencias.Application.CasosUso.Medicamentos.ValidarAlergias;

/// <summary>
/// CU18: Validar alergias del paciente contra un medicamento antes de prescribirlo (Médico).
/// Solo consulta: no guarda nada.
/// </summary>
[AutorizarRoles(RolesUrgencias.Medico)]
public sealed record ValidarAlergiasQuery(string Folio, string Medicamento)
    : IQuery<Resultado<ValidarAlergiasResponse>>;

public sealed record ValidarAlergiasResponse(
    string Folio,
    string Medicamento,
    bool Verificado,
    IReadOnlyList<string> Alergias,
    IReadOnlyList<string> Coincidencias,
    string? Aviso);
