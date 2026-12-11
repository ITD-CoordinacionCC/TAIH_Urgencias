using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Infrastructure.ModulosExternos.Http;

/// <summary>
/// Cliente HTTP de Imagenología (equipo 1), con el contrato que confirmó el 10 dic 2026:
/// - POST /api/solicitudes                    (claveOrigen evita duplicados: un reintento responde 200 con el mismo folio)
/// - GET  /api/solicitudes/{folioSolicitud}   SOLICITADA → PROGRAMADA → REALIZADA → INFORMADA (o CANCELADA / RECHAZADA)
/// - GET  /api/catalogo/estudios              catálogo activo
/// Se leen sus nombres tal cual (hallazgos, impresion, fechaInterpretacion, radiologoUuid).
/// realizadoEn y fechaInterpretacion llegan en UTC y aquí se pasan a hora local sin zona;
/// fechaActualizacion ya llega en hora local sin zona.
/// Token: hoy entra sin token (TokenUrl vacío en el .env); después usará el de Seguridad con rol SERVICIO.
/// </summary>
public sealed class ImagenologiaClienteHttp : ClienteModuloExternoHttpBase, IImagenologiaCliente
{
    private readonly TimeProvider _reloj;

    public ImagenologiaClienteHttp(
        IHttpClientFactory httpClientFactory,
        IGestorTokenModuloExterno gestorToken,
        ISolicitudExternaRepositorio solicitudRepositorio,
        IOptionsMonitor<OpcionesModulosExternos> opciones,
        ILogger<ImagenologiaClienteHttp> logger,
        TimeProvider? reloj = null)
        : base(
            DepartamentoExterno.Imagenologia,
            httpClientFactory,
            gestorToken,
            solicitudRepositorio,
            opciones,
            logger)
    {
        _reloj = reloj ?? TimeProvider.System;
    }

    public DepartamentoExterno Departamento => Modulo;

    public async Task<AcuseSolicitudEstudio> CrearSolicitudAsync(
        SolicitudEstudioImagen solicitud,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);

        var registro = new SolicitudExternaRegistro
        {
            ModuloOrigen = RolesUrgencias.CodigoModuloUrgencias,
            Modulo = DepartamentoExterno.Imagenologia,
            UidOrigen = solicitud.ClaveOrigen,
            PacienteUuid = solicitud.PacienteUuid,
            FolioIngreso = solicitud.FolioReferencia,
            Estado = EstadoSolicitudExternaRegistro.Pendiente
        };

        var payload = new
        {
            data = new
            {
                type = "solicitudEstudio",
                attributes = new
                {
                    moduloOrigen = RolesUrgencias.CodigoModuloUrgencias,
                    claveOrigen = solicitud.ClaveOrigen.ToString("D"),
                    folioReferencia = solicitud.FolioReferencia,
                    pacienteUuid = solicitud.PacienteUuid.ToString("D"),
                    estudio = CodigosImagenologia.DeEstudio(solicitud.Estudio),
                    prioridad = CodigosImagenologia.DePrioridad(solicitud.Prioridad),
                    medicoSolicitanteUuid = solicitud.MedicoSolicitanteUuid.ToString("D"),
                    indicaciones = solicitud.Indicaciones
                }
            }
        };

        var (_, sobre) = await EnviarConRegistroPrevioAsync<object, Sobre<AtributosSolicitud>>(
            registro,
            "/api/solicitudes",
            payload,
            r => (r.Data?.Attributes?.FolioSolicitud,
                  MapearEstadoRegistro(r.Data?.Attributes?.Estado),
                  r.Data?.Attributes?.Estado),
            cancellationToken);

        var a = sobre?.Data?.Attributes
            ?? throw new HttpRequestException("Imagenología respondió sin datos de la solicitud.");

        return new AcuseSolicitudEstudio(a.FolioSolicitud ?? string.Empty, a.Estado ?? CodigosImagenologia.EstadoSolicitada);
    }

    public async Task<EstadoEstudioImagenDto?> ConsultarSolicitudAsync(
        string folioSolicitud,
        CancellationToken cancellationToken = default)
    {
        var sobre = await ConsultarGetAsync<Sobre<AtributosSolicitud>>(
            $"/api/solicitudes/{Uri.EscapeDataString(folioSolicitud)}",
            cancellationToken);

        var a = sobre?.Data?.Attributes;
        if (a is null)
        {
            return null;
        }

        var realizacion = a.Realizacion is { } r
            ? new RealizacionEstudioDto(r.AccessionNumber, r.DicomStudyInstanceUid, r.PacsStudyId, ALocal(r.RealizadoEn))
            : null;

        var informe = a.Informe is { } i
            ? new InformeRadiologicoDto(i.Hallazgos, i.Impresion, ALocal(i.FechaInterpretacion), i.RadiologoUuid, i.Firmado ?? false)
            : null;

        return new EstadoEstudioImagenDto(
            a.FolioSolicitud ?? folioSolicitud,
            a.Estudio,
            a.Estado ?? string.Empty,
            a.FechaActualizacion,
            a.MotivoCancelacion,
            realizacion,
            informe);
    }

    public async Task<IReadOnlyList<EstudioCatalogoDto>> ObtenerCatalogoAsync(
        CancellationToken cancellationToken = default)
    {
        var lista = await ConsultarGetAsync<SobreLista<AtributosCatalogo>>("/api/catalogo/estudios", cancellationToken);

        return (lista?.Data ?? [])
            .Select(d => d.Attributes)
            .Where(a => a is not null && !string.IsNullOrWhiteSpace(a.Codigo))
            .Select(a => new EstudioCatalogoDto(
                a!.Codigo!,
                a.Nombre ?? a.Codigo!,
                a.Modalidad,
                a.RequiereContraste ?? false,
                a.Indicaciones))
            .ToList();
    }

    /// <summary>Para CU23: estado genérico del estudio; null si Imagenología no conoce el folio.</summary>
    public async Task<EstadoSolicitudExterna?> ConsultarEstadoAsync(
        string folioExterno,
        CancellationToken cancellationToken = default)
    {
        var estado = await ConsultarSolicitudAsync(folioExterno, cancellationToken);
        return estado?.AEstadoGenerico(_reloj.GetUtcNow());
    }

    /// <summary>UTC con zona → hora local sin zona (contrato del hospital).</summary>
    private DateTime? ALocal(DateTimeOffset? fecha) =>
        fecha is { } f ? TimeZoneInfo.ConvertTime(f, _reloj.LocalTimeZone).DateTime : null;

    private static EstadoSolicitudExternaRegistro MapearEstadoRegistro(string? estado) => estado?.ToUpperInvariant() switch
    {
        CodigosImagenologia.EstadoRechazada => EstadoSolicitudExternaRegistro.Rechazada,
        CodigosImagenologia.EstadoCancelada => EstadoSolicitudExternaRegistro.Cancelada,
        CodigosImagenologia.EstadoInformada => EstadoSolicitudExternaRegistro.Atendida,
        _ => EstadoSolicitudExternaRegistro.Enviada
    };

    private sealed record Sobre<T>(DatosSobre<T>? Data);

    private sealed record SobreLista<T>(List<DatosSobre<T>>? Data);

    private sealed record DatosSobre<T>(string? Type, T? Attributes);

    private sealed record AtributosSolicitud(
        string? FolioSolicitud,
        string? Estudio,
        string? Estado,
        DateTime? FechaActualizacion,
        string? MotivoCancelacion,
        AtributosRealizacion? Realizacion,
        AtributosInforme? Informe);

    private sealed record AtributosRealizacion(
        string? AccessionNumber,
        string? DicomStudyInstanceUid,
        string? PacsStudyId,
        DateTimeOffset? RealizadoEn);

    private sealed record AtributosInforme(
        Guid? RadiologoUuid,
        string? Hallazgos,
        string? Impresion,
        DateTimeOffset? FechaInterpretacion,
        bool? Firmado);

    private sealed record AtributosCatalogo(
        string? Codigo,
        string? Nombre,
        string? Modalidad,
        bool? RequiereContraste,
        string? Indicaciones);
}
