using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Constantes;

namespace Urgencias.Application.CasosUso.Traslado.ConsultarSolicitudPiso;

/// <summary>CU25 (seguimiento): consulta en Piso el estado de la solicitud por su folio.</summary>
[AutorizarRoles(RolesUrgencias.Medico, RolesUrgencias.Enfermeria)]
public sealed record ConsultarSolicitudPisoQuery(string FolioSolicitud)
    : IQuery<Resultado<EstadoSolicitudIngresoPisoDto>>;
