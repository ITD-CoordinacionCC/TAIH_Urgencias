using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Constantes;

namespace Urgencias.Application.CasosUso.Traslado.ConsultarProcedimientosQuirofano;

/// <summary>
/// CU24 (apoyo): catálogo de procedimientos de Quirófano para que el médico elija la claveProcedimiento.
/// </summary>
[AutorizarRoles(RolesUrgencias.Medico)]
public sealed record ConsultarProcedimientosQuirofanoQuery()
    : IQuery<Resultado<IReadOnlyList<ProcedimientoQuirurgicoDto>>>;
