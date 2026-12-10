using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Infrastructure.ModulosExternos.Http;

/// <summary>
/// Cliente HTTP de Piso Hospitalario (equipo 3, puerto 5106 según el contrato general).
/// [Suposición]: rutas propuestas por Urgencias con el mismo patrón que Quirófano; se ajustan
/// cuando Piso publique su contrato. Token, 5 s, reintentos y registro previo vienen de la base.
/// - GET  /api/externa/v1/camas/disponibles
/// - POST /api/externa/v1/solicitudes-ingreso
/// - GET  /api/externa/v1/solicitudes-ingreso/{folioSolicitud}
/// </summary>
public sealed class PisoHospitalarioClienteHttp : ClienteModuloExternoHttpBase, IPisoHospitalarioCliente
{
    public PisoHospitalarioClienteHttp(
        IHttpClientFactory httpClientFactory,
        IGestorTokenModuloExterno gestorToken,
        ISolicitudExternaRepositorio solicitudRepositorio,
        IOptionsMonitor<OpcionesModulosExternos> opciones,
        ILogger<PisoHospitalarioClienteHttp> logger)
        : base(
            DepartamentoExterno.PisoHospitalario,
            httpClientFactory,
            gestorToken,
            solicitudRepositorio,
            opciones,
            logger)
    {
    }

    public async Task<IReadOnlyList<DisponibilidadPisoDto>> ObtenerDisponibilidadAsync(
        CancellationToken cancellationToken = default)
    {
        var sobre = await ConsultarGetAsync<Sobre<List<AtributosDisponibilidad>>>(
            "/api/externa/v1/camas/disponibles",
            cancellationToken);

        return (sobre?.Data?.Attributes ?? [])
            .Select(a => (Servicio: LeerServicio(a.Servicio), a.CamasDisponibles))
            .Where(a => a.Servicio is not null)
            .Select(a => new DisponibilidadPisoDto(a.Servicio!.Value, a.CamasDisponibles))
            .ToList();
    }

    public async Task<AcuseSolicitudIngresoPiso> EnviarSolicitudIngresoAsync(
        SolicitudIngresoPiso solicitud,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);

        var registro = new SolicitudExternaRegistro
        {
            ModuloOrigen = RolesUrgencias.CodigoModuloUrgencias,
            Modulo = DepartamentoExterno.PisoHospitalario,
            UidOrigen = solicitud.ClaveOrigen,
            PacienteUuid = solicitud.PacienteUuid,
            FolioIngreso = solicitud.FolioReferencia,
            Estado = EstadoSolicitudExternaRegistro.Pendiente
        };

        var payload = new
        {
            data = new
            {
                type = "solicitudIngreso",
                attributes = new
                {
                    moduloOrigen = RolesUrgencias.CodigoModuloUrgencias,
                    claveOrigen = solicitud.ClaveOrigen.ToString("D"),
                    folioReferencia = solicitud.FolioReferencia,
                    pacienteUuid = solicitud.PacienteUuid.ToString("D"),
                    medicoSolicitanteUuid = solicitud.MedicoSolicitanteUuid.ToString("D"),
                    servicioDestino = EscribirServicio(solicitud.ServicioDestino),
                    diagnosticos = solicitud.Diagnosticos.Select(d => new
                    {
                        codigoCie10 = d.CodigoCie10,
                        descripcion = d.Descripcion,
                        tipo = d.Tipo,
                        certeza = d.Certeza
                    }),
                    prioridad = solicitud.EsUrgente ? "URGENTE" : "NORMAL",
                    motivo = solicitud.Motivo,
                    edadPaciente = solicitud.EdadPaciente,
                    pacienteEmbarazada = solicitud.PacienteEmbarazada,
                    sangreEstabilizacion = solicitud.SangreEstabilizacion
                }
            }
        };

        var (_, sobre) = await EnviarConRegistroPrevioAsync<object, Sobre<AtributosAcuse>>(
            registro,
            "/api/externa/v1/solicitudes-ingreso",
            payload,
            r => (r.Data?.Attributes?.FolioSolicitud,
                  MapearEstado(r.Data?.Attributes?.Estado),
                  r.Data?.Attributes?.Estado),
            cancellationToken);

        var a = sobre?.Data?.Attributes
            ?? throw new HttpRequestException("Piso Hospitalario respondió sin datos de la solicitud.");

        return new AcuseSolicitudIngresoPiso(a.FolioSolicitud ?? string.Empty, a.Estado ?? "SOLICITADA", a.FechaSolicitud);
    }

    public async Task<EstadoSolicitudIngresoPisoDto?> ConsultarSolicitudAsync(
        string folioSolicitud,
        CancellationToken cancellationToken = default)
    {
        var sobre = await ConsultarGetAsync<Sobre<AtributosEstado>>(
            $"/api/externa/v1/solicitudes-ingreso/{Uri.EscapeDataString(folioSolicitud)}",
            cancellationToken);

        var a = sobre?.Data?.Attributes;
        if (a is null)
        {
            return null;
        }

        var cama = a.Cama is null || string.IsNullOrWhiteSpace(a.Cama.ClaveCama)
            ? null
            : new CamaAsignadaDto(a.Cama.ClaveCama, a.Cama.Servicio, a.Cama.FechaAsignacion);

        return new EstadoSolicitudIngresoPisoDto(
            a.FolioSolicitud ?? folioSolicitud, a.FolioReferencia, a.Estado ?? string.Empty, a.MotivoRechazo, cama);
    }

    private static string EscribirServicio(ServicioDestinoPiso servicio) =>
        servicio == ServicioDestinoPiso.TerapiaIntensiva ? "TERAPIA_INTENSIVA" : "HOSPITALIZACION";

    private static ServicioDestinoPiso? LeerServicio(string? servicio) => servicio?.ToUpperInvariant() switch
    {
        "HOSPITALIZACION" => ServicioDestinoPiso.Hospitalizacion,
        "TERAPIA_INTENSIVA" => ServicioDestinoPiso.TerapiaIntensiva,
        _ => null
    };

    private static EstadoSolicitudExternaRegistro MapearEstado(string? estado) => estado?.ToUpperInvariant() switch
    {
        "RECHAZADA" => EstadoSolicitudExternaRegistro.Rechazada,
        "CANCELADA" => EstadoSolicitudExternaRegistro.Cancelada,
        "CAMA_ASIGNADA" => EstadoSolicitudExternaRegistro.Atendida,
        _ => EstadoSolicitudExternaRegistro.Enviada
    };

    private sealed record Sobre<T>(DatosSobre<T>? Data);

    private sealed record DatosSobre<T>(string? Type, T? Attributes);

    private sealed record AtributosDisponibilidad(string? Servicio, int CamasDisponibles);

    private sealed record AtributosAcuse(string? FolioSolicitud, string? Estado, DateTime? FechaSolicitud);

    private sealed record AtributosEstado(
        string? FolioSolicitud,
        string? FolioReferencia,
        string? Estado,
        string? MotivoRechazo,
        AtributosCama? Cama);

    private sealed record AtributosCama(string? ClaveCama, string? Servicio, DateTime? FechaAsignacion);
}
