using System.Net;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;

namespace Urgencias.Infrastructure.ModulosExternos.Simulados;

/// <summary>
/// SIMULADO de Expediente (EXP-5 documentos y EXP-8 fallecimientos) mientras publican su IP.
/// Sin estado: el folio del documento se deriva del folioReferencia (un reenvío devuelve el mismo folio).
/// Responde FIRMADO como Expediente. Rechaza (400) una defunción sin causa CIE-10.
/// </summary>
public sealed class ExpedienteReportesClienteSimulado : IExpedienteReportesCliente
{
    public const string PrefijoFolio = "EXP-DOC-SIM-";

    public Task<AcuseDocumentoExpediente> EnviarDocumentoClinicoAsync(
        DocumentoClinicoExpediente documento,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(documento);
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult(new AcuseDocumentoExpediente(documento.FolioReferencia, Folio(documento.FolioReferencia), "FIRMADO"));
    }

    public Task<AcuseDocumentoExpediente> RegistrarFallecimientoAsync(
        FallecimientoExpediente fallecimiento,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fallecimiento);
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(fallecimiento.CausaCie10))
        {
            throw new HttpRequestException("causaCie10 es obligatorio (simulado).", null, HttpStatusCode.BadRequest);
        }

        return Task.FromResult(new AcuseDocumentoExpediente(fallecimiento.FolioReferencia, Folio(fallecimiento.FolioReferencia), "FIRMADO"));
    }

    /// <summary>Folio estable a partir del folioReferencia (máx. 30 caracteres).</summary>
    public static string Folio(string folioReferencia)
    {
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(folioReferencia)));
        return $"{PrefijoFolio}{hash[..12]}";
    }
}
