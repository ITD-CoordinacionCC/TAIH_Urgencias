using Urgencias.Application.ModulosExternos.Contratos;

namespace Urgencias.Application.ModulosExternos;

/// <summary>
/// Envío del reporte de atención a Expediente Clínico (CU29), incluida la defunción (EXP-8, CU26).
/// Separado de IExpedienteClinicoCliente (consultas de A) para no mezclar responsabilidades.
/// [Suposición]: ruta y formato propuestos por Urgencias el 10 dic, pendientes de confirmar por Expediente.
/// </summary>
public interface IExpedienteReportesCliente
{
    /// <summary>
    /// Lanza HttpRequestException con StatusCode 4xx si Expediente rechaza el reporte,
    /// o una excepción transitoria (timeout, red, 5xx) si no responde.
    /// Repetir la misma ClaveOrigen no duplica el documento.
    /// </summary>
    Task<AcuseReporteExpediente> EnviarReporteAtencionAsync(
        ReporteAtencionUrgencias reporte,
        CancellationToken cancellationToken = default);
}
