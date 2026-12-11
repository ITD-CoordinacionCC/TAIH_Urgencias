using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Constantes;

namespace Urgencias.Application.CasosUso.Egreso.ConsultarReporteAtencion;

/// <summary>
/// CU29: Consultar el reporte de atención de un folio egresado, tal como se manda a Expediente,
/// junto con el estado del envío. Lee de un nodo secundario (CQRS).
/// </summary>
[AutorizarRoles(RolesUrgencias.Medico, RolesUrgencias.Enfermeria)]
public sealed record ConsultarReporteAtencionQuery(string Folio)
    : IQuery<Resultado<ReporteAtencionConEnvioDto>>;

public sealed record ReporteAtencionConEnvioDto(
    ReporteAtencionUrgencias Reporte,
    string NombrePaciente,
    string MedicoEgreso,
    string EstadoEnvio,
    string? FolioDocumentoExpediente,
    string? MotivoRechazo,
    DateTimeOffset? FechaUltimoEnvioUtc);
