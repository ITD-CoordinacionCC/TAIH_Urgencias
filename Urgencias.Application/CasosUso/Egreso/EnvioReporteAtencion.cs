using System.Net;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;

namespace Urgencias.Application.CasosUso.Egreso;

/// <summary>Resultado de un intento de envío del reporte a Expediente.</summary>
public sealed record ResultadoEnvioReporte(string Estado, string? FolioDocumento, string? Motivo);

/// <summary>
/// Manda el reporte de atención a Expediente y guarda el resultado (CU29). Lo usan CU26 (al egresar)
/// y el reenvío. Nunca lanza por fallas de Expediente: el egreso ya quedó guardado y el reporte
/// queda PENDIENTE_ENVIO para reenviarlo con la misma ClaveOrigen.
/// </summary>
public static class EnvioReporteAtencion
{
    public static async Task<ResultadoEnvioReporte> EnviarAsync(
        IngresoUrgencias ingreso,
        IExpedienteReportesCliente cliente,
        IRegistroClinicoRepositorio registro,
        CancellationToken cancellationToken)
    {
        var reporte = ReporteAtencionMapeo.Construir(ingreso);
        ResultadoEnvioReporte resultado;

        try
        {
            var acuse = await cliente.EnviarReporteAtencionAsync(reporte, cancellationToken);
            resultado = new ResultadoEnvioReporte(EgresoUrgencias.EnvioEnviado, acuse.FolioDocumento, null);
        }
        catch (HttpRequestException ex) when (EsRechazoDeDatos(ex.StatusCode))
        {
            resultado = new ResultadoEnvioReporte(EgresoUrgencias.EnvioRechazado, null, ex.Message);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested &&
                                   ex is HttpRequestException or TimeoutException or TaskCanceledException)
        {
            resultado = new ResultadoEnvioReporte(EgresoUrgencias.EnvioPendiente, null, "Expediente Clínico no respondió; se puede reenviar.");
        }

        await registro.ActualizarEnvioReporteAsync(
            ingreso.Id, resultado.Estado, resultado.FolioDocumento, resultado.Motivo, DateTimeOffset.UtcNow, cancellationToken);

        return resultado;
    }

    private static bool EsRechazoDeDatos(HttpStatusCode? status) =>
        status is >= HttpStatusCode.BadRequest and < HttpStatusCode.InternalServerError
        and not HttpStatusCode.Unauthorized
        and not HttpStatusCode.RequestTimeout
        and not HttpStatusCode.TooManyRequests;
}
