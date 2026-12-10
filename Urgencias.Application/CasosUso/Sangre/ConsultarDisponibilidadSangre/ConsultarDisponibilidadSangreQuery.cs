using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Sangre.ConsultarDisponibilidadSangre;

/// <summary>
/// Apoyo de CU15: antes de pedir, el médico ve si Banco tiene el componente para el grupo y Rh
/// del paciente (GET /api/v1/disponibilidad). Si el grupo no se conoce, se pregunta sin él.
/// </summary>
[AutorizarRoles(RolesUrgencias.Medico)]
public sealed record ConsultarDisponibilidadSangreQuery(
    string Folio,
    ComponenteSanguineo Componente)
    : IQuery<Resultado<DisponibilidadSangreResponse>>;

public sealed record DisponibilidadSangreResponse(
    string Folio,
    string Componente,
    GrupoSanguineo? GrupoSanguineo,
    FactorRh? FactorRh,
    bool Disponible);
