using System.Net;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Enums;

namespace Urgencias.Infrastructure.ModulosExternos.Simulados;

/// <summary>
/// SIMULADO de Piso Hospitalario (equipo 3), con el formato de folio y estados que Piso confirmó.
/// No guarda nada en memoria (funciona igual con varias réplicas de la API):
/// - El folio se deriva de la ClaveOrigen: un reenvío devuelve el mismo folio.
/// - Consultar: cualquier folio generado aquí se reporta como SOLICITADA, sin cama todavía.
/// </summary>
public sealed class PisoHospitalarioClienteSimulado : IPisoHospitalarioCliente
{
    public const string PrefijoFolio = "PH-RC-SIM-";

    private static readonly IReadOnlyList<DisponibilidadPisoDto> Disponibilidad =
    [
        new(ServicioDestinoPiso.Hospitalizacion, 5),
        new(ServicioDestinoPiso.TerapiaIntensiva, 1)
    ];

    public Task<IReadOnlyList<DisponibilidadPisoDto>> ObtenerDisponibilidadAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Disponibilidad);
    }

    public Task<AcuseSolicitudIngresoPiso> EnviarSolicitudIngresoAsync(
        SolicitudIngresoPiso solicitud,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        cancellationToken.ThrowIfCancellationRequested();

        if (solicitud.Diagnosticos.Count == 0)
        {
            throw new HttpRequestException(
                "La solicitud de ingreso debe traer al menos un diagnóstico (simulado).",
                null,
                HttpStatusCode.BadRequest);
        }

        var acuse = new AcuseSolicitudIngresoPiso(GenerarFolio(solicitud.ClaveOrigen), "SOLICITADA", DateTime.Now);
        return Task.FromResult(acuse);
    }

    public Task<EstadoSolicitudIngresoPisoDto?> ConsultarSolicitudAsync(
        string folioSolicitud,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(folioSolicitud) || !folioSolicitud.StartsWith(PrefijoFolio, StringComparison.Ordinal))
        {
            return Task.FromResult<EstadoSolicitudIngresoPisoDto?>(null);
        }

        return Task.FromResult<EstadoSolicitudIngresoPisoDto?>(
            new EstadoSolicitudIngresoPisoDto(folioSolicitud, null, "SOLICITADA", null, null));
    }

    public static string GenerarFolio(Guid claveOrigen) =>
        $"{PrefijoFolio}{claveOrigen.ToString("N")[..12].ToUpperInvariant()}";
}
