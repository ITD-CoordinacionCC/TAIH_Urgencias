using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Constantes;

namespace Urgencias.Application.CasosUso.Traslado.ConsultarDisponibilidadPiso;

/// <summary>CU25 (apoyo): total de camas libres en Piso, para decidir si se envía al paciente.</summary>
[AutorizarRoles(RolesUrgencias.Medico, RolesUrgencias.Enfermeria)]
public sealed record ConsultarDisponibilidadPisoQuery()
    : IQuery<Resultado<DisponibilidadPisoDto>>;
