using Urgencias.Application.ModulosExternos.Contratos;

namespace Urgencias.Application.ModulosExternos;

/// <summary>
/// Envío de documentos a Expediente Clínico (equipo 9), contrato confirmado el 10 dic:
/// - EXP-5 POST /api/documentos-clinicos: nota inicial, notas de evolución y reporte de atención (CU29).
/// - EXP-8 POST /api/fallecimientos: defunción (CU26).
/// Separado de IExpedienteClinicoCliente (consultas de A) para no mezclar responsabilidades.
/// Ambos lanzan HttpRequestException con StatusCode 4xx si Expediente rechaza los datos, o una excepción
/// transitoria (timeout, red, 5xx) si no responde. Repetir el mismo folioReferencia no duplica nada.
/// </summary>
public interface IExpedienteReportesCliente
{
    Task<AcuseDocumentoExpediente> EnviarDocumentoClinicoAsync(
        DocumentoClinicoExpediente documento,
        CancellationToken cancellationToken = default);

    /// <summary>Un 409 (ya registrado) se devuelve como acuse con estado YA_REGISTRADO, no como error.</summary>
    Task<AcuseDocumentoExpediente> RegistrarFallecimientoAsync(
        FallecimientoExpediente fallecimiento,
        CancellationToken cancellationToken = default);
}
