using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Constantes;

namespace Urgencias.Application.CasosUso.Traslado.ConsultarSolicitudCirugia;

/// <summary>
/// CU24 (seguimiento): consulta en Quirófano si la solicitud ya se programó, se rechazó o se canceló.
/// Quirófano no manda avisos; quien pide, pregunta (regla 5 del contrato general).
/// </summary>
[AutorizarRoles(RolesUrgencias.Medico, RolesUrgencias.Enfermeria)]
public sealed record ConsultarSolicitudCirugiaQuery(string FolioSolicitud)
    : IQuery<Resultado<EstadoSolicitudCirugiaDto>>;
