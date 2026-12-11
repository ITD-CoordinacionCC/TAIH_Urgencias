using System.Net;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;

namespace Urgencias.Infrastructure.ModulosExternos.Simulados;

/// <summary>
/// SIMULADO del envío de reportes a Expediente Clínico (CU29) mientras Expediente confirma su ruta.
/// Sin estado: el folio del documento se deriva de la ClaveOrigen (un reenvío devuelve el mismo folio).
/// Rechaza (400) un reporte sin diagnósticos, salvo alta voluntaria o defunción.
/// </summary>
public sealed class ExpedienteReportesClienteSimulado : IExpedienteReportesCliente
{
    public const string PrefijoFolio = "EXP-DOC-SIM-";

    public Task<AcuseReporteExpediente> EnviarReporteAtencionAsync(
        ReporteAtencionUrgencias reporte,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reporte);
        cancellationToken.ThrowIfCancellationRequested();

        var permiteSinDiagnostico = reporte.TipoEgreso is "ALTA_VOLUNTARIA" or "DEFUNCION";
        if (reporte.Diagnosticos.Count == 0 && !permiteSinDiagnostico)
        {
            throw new HttpRequestException(
                "El reporte debe traer al menos un diagnóstico (simulado).", null, HttpStatusCode.BadRequest);
        }

        var folio = $"{PrefijoFolio}{reporte.ClaveOrigen.ToString("N")[..12].ToUpperInvariant()}";
        return Task.FromResult(new AcuseReporteExpediente(folio, "RECIBIDO"));
    }
}
