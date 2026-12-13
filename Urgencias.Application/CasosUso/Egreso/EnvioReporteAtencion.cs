using System.Net;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;

namespace Urgencias.Application.CasosUso.Egreso;

/// <summary>Resultado de un intento de envío a Expediente. FolioDocumento es el del reporte (-REP).</summary>
public sealed record ResultadoEnvioReporte(string Estado, string? FolioDocumento, string? Motivo, int DocumentosEnviados);

/// <summary>
/// Manda a Expediente los documentos del folio (CU29) y guarda el resultado. Lo usan CU26 (al egresar)
/// y el reenvío. Orden que pidió Expediente: nota inicial, notas de evolución, reporte y, al final, la defunción.
/// Como la llave es el folioReferencia, un reenvío repite el envío completo sin duplicar (Expediente responde 200).
/// Nunca lanza por fallas de Expediente: el egreso ya quedó guardado y queda PENDIENTE_ENVIO.
/// </summary>
public static class EnvioReporteAtencion
{
    public static async Task<ResultadoEnvioReporte> EnviarAsync(
        IngresoUrgencias ingreso,
        IExpedienteReportesCliente cliente,
        IRegistroClinicoRepositorio registro,
        CancellationToken cancellationToken)
    {
        var paquete = PaqueteExpedienteMapeo.Construir(ingreso);
        var enviados = 0;
        string? folioReporte = null;
        string? enviando = null;
        ResultadoEnvioReporte resultado;

        try
        {
            foreach (var documento in paquete.Documentos)
            {
                enviando = documento.FolioReferencia;
                var acuse = await cliente.EnviarDocumentoClinicoAsync(documento, cancellationToken);
                enviados++;

                if (documento.FolioReferencia == paquete.FolioReporte)
                {
                    folioReporte = acuse.FolioDocumento;
                }
            }

            if (paquete.Fallecimiento is { } fallecimiento)
            {
                enviando = fallecimiento.FolioReferencia;
                await cliente.RegistrarFallecimientoAsync(fallecimiento, cancellationToken);
                enviados++;
            }

            resultado = new ResultadoEnvioReporte(EgresoUrgencias.EnvioEnviado, folioReporte, null, enviados);
        }
        catch (HttpRequestException ex) when (EsRechazoDeDatos(ex.StatusCode))
        {
            resultado = new ResultadoEnvioReporte(
                EgresoUrgencias.EnvioRechazado, folioReporte, $"Expediente rechazó {enviando}: {ex.Message}", enviados);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested &&
                                   ex is HttpRequestException or TimeoutException or TaskCanceledException)
        {
            resultado = new ResultadoEnvioReporte(
                EgresoUrgencias.EnvioPendiente, folioReporte,
                $"Expediente Clínico no respondió ({enviados} de {paquete.Documentos.Count + (paquete.Fallecimiento is null ? 0 : 1)} enviados); se puede reenviar.",
                enviados);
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
