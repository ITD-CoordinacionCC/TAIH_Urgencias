using System.Net;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;

namespace Urgencias.Infrastructure.ModulosExternos.Simulados;

/// <summary>
/// SIMULADO de Quirófano (equipo 8) con los JSON de ejemplo de su contrato (INTEGRACION-URGENCIAS).
/// No guarda nada en memoria, así funciona igual con varias réplicas de la API:
/// - El folio se deriva de la ClaveOrigen, por lo que un reenvío devuelve el mismo folio (como el real).
/// - Consultar: cualquier folio generado por este simulador se reporta como SOLICITADA.
/// </summary>
public sealed class QuirofanoClienteSimulado : IQuirofanoCliente
{
    public const string PrefijoFolio = "QX-SOL-SIM-";

    private static readonly IReadOnlyList<ProcedimientoQuirurgicoDto> Catalogo =
    [
        new("PRC-001", "Apendicectomía", "CIRUGIA_GENERAL", 60),
        new("PRC-002", "Colecistectomía laparoscópica", "CIRUGIA_GENERAL", 90),
        new("PRC-003", "Laparotomía exploradora", "CIRUGIA_GENERAL", 120),
        new("PRC-004", "Reducción abierta de fractura de fémur", "TRAUMATOLOGIA", 150)
    ];

    public Task<IReadOnlyList<ProcedimientoQuirurgicoDto>> ObtenerProcedimientosAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Catalogo);
    }

    public Task<AcuseSolicitudCirugia> EnviarSolicitudCirugiaAsync(
        SolicitudCirugia solicitud,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        cancellationToken.ThrowIfCancellationRequested();

        // Mismas validaciones que describe el contrato de Quirófano (400 con lista de mensajes).
        if (!Catalogo.Any(p => string.Equals(p.ClaveProcedimiento, solicitud.ClaveProcedimiento, StringComparison.OrdinalIgnoreCase)))
        {
            throw new HttpRequestException(
                $"El procedimiento '{solicitud.ClaveProcedimiento}' no existe en el catálogo de Quirófano (simulado).",
                null,
                HttpStatusCode.BadRequest);
        }

        if (solicitud.RequiereSangre && (string.IsNullOrWhiteSpace(solicitud.ComponenteSangre) || solicitud.UnidadesSangre is null))
        {
            throw new HttpRequestException(
                "La solicitud requiere sangre, pero no indica cuántas unidades.",
                null,
                HttpStatusCode.BadRequest);
        }

        var acuse = new AcuseSolicitudCirugia(
            GenerarFolio(solicitud.ClaveOrigen),
            "SOLICITADA",
            DateTime.Now,
            []);

        return Task.FromResult(acuse);
    }

    public Task<EstadoSolicitudCirugiaDto?> ConsultarSolicitudAsync(
        string folioSolicitud,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(folioSolicitud) || !folioSolicitud.StartsWith(PrefijoFolio, StringComparison.Ordinal))
        {
            return Task.FromResult<EstadoSolicitudCirugiaDto?>(null);
        }

        var estado = new EstadoSolicitudCirugiaDto(folioSolicitud, null, "SOLICITADA", null, null);
        return Task.FromResult<EstadoSolicitudCirugiaDto?>(estado);
    }

    public static string GenerarFolio(Guid claveOrigen) =>
        $"{PrefijoFolio}{claveOrigen.ToString("N")[..12].ToUpperInvariant()}";
}
