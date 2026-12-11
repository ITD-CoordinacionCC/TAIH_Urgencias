using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.SolicitudesExternas.ActualizarEstadoSolicitudes;

/// <summary>
/// CU23: Consultar el estado de las solicitudes externas de un folio (Banco de Sangre, Imagenología,
/// Almacén y Farmacia). Es comando porque además de consultar guarda el estado nuevo.
/// - Si un módulo no responde, se muestra el último estado conocido con un aviso; la consulta sigue con los demás.
/// - Las solicitudes pendientes de envío solo se muestran: se reintentan desde su propio caso de uso.
/// </summary>
[AutorizarRoles(RolesUrgencias.Medico, RolesUrgencias.Enfermeria)]
public sealed record ActualizarEstadoSolicitudesCommand(string Folio)
    : ICommand<Resultado<EstadoSolicitudesResponse>>;

public sealed record SolicitudExternaEstadoDto(
    DepartamentoExterno Modulo,
    string Descripcion,
    string? FolioExterno,
    string EstadoModulo,
    EstadoSolicitud EstadoGeneral,
    string? Detalle,
    bool PendienteEnvio,
    bool Actualizada,
    DateTimeOffset FechaSolicitudUtc,
    DateTimeOffset? FechaUltimaConsultaUtc);

public sealed record EstadoSolicitudesResponse(
    string Folio,
    IReadOnlyList<SolicitudExternaEstadoDto> Solicitudes,
    IReadOnlyList<string> Avisos);
