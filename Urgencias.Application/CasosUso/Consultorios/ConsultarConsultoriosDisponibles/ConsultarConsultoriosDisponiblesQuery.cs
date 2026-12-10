using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Constantes;

namespace Urgencias.Application.CasosUso.Consultorios.ConsultarConsultoriosDisponibles;

/// <summary>
/// CU01 (EJEMPLO DE QUERY): Consultar consultorios de urgencias disponibles y su médico asignado.
/// Trabajo Social asigna al médico; Urgencias solo consulta.
/// </summary>
[AutorizarRoles(RolesUrgencias.Recepcionista, RolesUrgencias.Enfermeria, RolesUrgencias.Medico)]
public sealed record ConsultarConsultoriosDisponiblesQuery(string? Area = null)
    : IQuery<Resultado<IReadOnlyList<ConsultorioDisponibleDto>>>;
