using System.Net;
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
/// Cliente HTTP real de Banco de Sangre (equipo 7), alineado a TAHI_BancoSangre (/api/v1):
/// - POST /api/v1/solicitudes                     (idempotente por uidSolicitudOrigen)
/// - POST /api/v1/solicitudes/{folio}/adicionales (exige uidSolicitudOrigen, componente, cantidad, prioridad)
/// - GET  /api/v1/solicitudes/{folio}             (estado, entregadas, pendientesDeEntrega, motivo)
/// - GET  /api/v1/disponibilidad?componente=...   (200 OK con disponibles >= 0; 503 solo si falla BD)
/// Nota: Banco exige HTTPS y token OIDC con scopes (banco-sangre.lectura, banco-sangre.solicitudes).
/// </summary>
public sealed class BancoDeSangreClienteHttp : ClienteModuloExternoHttpBase, IBancoDeSangreCliente
{
    public BancoDeSangreClienteHttp(
        IHttpClientFactory httpClientFactory,
        IGestorTokenModuloExterno gestorToken,
        ISolicitudExternaRepositorio solicitudRepositorio,
        IOptionsMonitor<OpcionesModulosExternos> opciones,
        ILogger<BancoDeSangreClienteHttp> logger)
        : base(
            DepartamentoExterno.BancoDeSangre,
            httpClientFactory,
            gestorToken,
            solicitudRepositorio,
            opciones,
            logger)
    {
    }

    public DepartamentoExterno Departamento => Modulo;

    public async Task<AcuseSolicitudSangre> CrearSolicitudAsync(
        SolicitudSangre solicitud,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);

        var registro = new SolicitudExternaRegistro
        {
            ModuloOrigen = RolesUrgencias.CodigoModuloUrgencias,
            Modulo = DepartamentoExterno.BancoDeSangre,
            UidOrigen = solicitud.UidSolicitudOrigen,
            PacienteUuid = solicitud.UidPaciente,
            Estado = EstadoSolicitudExternaRegistro.Pendiente
        };

        var payload = new
        {
            uidSolicitudOrigen = solicitud.UidSolicitudOrigen.ToString("D"),
            uidPaciente = solicitud.UidPaciente.ToString("D"),
            componente = CodigosBancoSangre.DeComponente(solicitud.Componente),
            cantidad = solicitud.Cantidad,
            prioridad = CodigosBancoSangre.DePrioridad(solicitud.Prioridad),
            uidTriage = solicitud.UidTriage.ToString("D")
        };

        var (_, respuesta) = await EnviarConRegistroPrevioAsync<object, RespuestaSolicitudDto>(
            registro,
            "/api/v1/solicitudes",
            payload,
            r => (r.Folio, MapearEstadoRegistro(r.Estado), r.Estado),
            cancellationToken);

        var folio = respuesta?.Folio
            ?? throw new HttpRequestException("Banco de Sangre respondió sin folio de solicitud.");

        return new AcuseSolicitudSangre(folio, respuesta.Estado ?? CodigosBancoSangre.EstadoRecibida);
    }

    public async Task<AcuseSolicitudSangre> SolicitarAdicionalesAsync(
        string folioBancoSangre,
        AdicionalSangre adicional,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(adicional);

        var componente = adicional.Componente ?? ComponenteSanguineo.Eritrocitos;
        var prioridad = adicional.Prioridad ?? PrioridadSangre.Urgente;

        var registro = new SolicitudExternaRegistro
        {
            ModuloOrigen = RolesUrgencias.CodigoModuloUrgencias,
            Modulo = DepartamentoExterno.BancoDeSangre,
            UidOrigen = adicional.UidSolicitudOrigen,
            FolioExterno = folioBancoSangre,
            Estado = EstadoSolicitudExternaRegistro.Pendiente
        };

        var payload = new
        {
            uidSolicitudOrigen = adicional.UidSolicitudOrigen.ToString("D"),
            componente = CodigosBancoSangre.DeComponente(componente),
            cantidad = adicional.Cantidad,
            prioridad = CodigosBancoSangre.DePrioridad(prioridad)
        };

        var (_, respuesta) = await EnviarConRegistroPrevioAsync<object, RespuestaAdicionalDto>(
            registro,
            $"/api/v1/solicitudes/{Uri.EscapeDataString(folioBancoSangre)}/adicionales",
            payload,
            r => (r.Folio ?? folioBancoSangre, MapearEstadoRegistro(r.Estado), r.Estado),
            cancellationToken);

        return new AcuseSolicitudSangre(
            respuesta?.Folio ?? folioBancoSangre,
            respuesta?.Estado ?? CodigosBancoSangre.EstadoRecibida);
    }

    public async Task<EstadoSolicitudSangreDto?> ConsultarSolicitudAsync(
        string folioBancoSangre,
        CancellationToken cancellationToken = default)
    {
        var detalle = await ConsultarGetAsync<DetalleSolicitudDto>(
            $"/api/v1/solicitudes/{Uri.EscapeDataString(folioBancoSangre)}",
            cancellationToken);

        if (detalle is null)
        {
            return null;
        }

        return new EstadoSolicitudSangreDto(
            detalle.Folio ?? folioBancoSangre,
            detalle.Estado ?? CodigosBancoSangre.EstadoRecibida,
            detalle.Entregadas,
            detalle.Motivo,
            FechaActualizacion: null);
    }

    public async Task<bool> ConsultarDisponibilidadAsync(
        ComponenteSanguineo componente,
        GrupoSanguineo? grupo,
        FactorRh? factorRh,
        CancellationToken cancellationToken = default)
    {
        var codigo = CodigosBancoSangre.DeComponente(componente);
        try
        {
            var respuesta = await ConsultarGetAsync<DisponibilidadDto>(
                $"/api/v1/disponibilidad?componente={Uri.EscapeDataString(codigo)}",
                cancellationToken);

            return respuesta is not null && respuesta.Disponibles > 0;
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.ServiceUnavailable)
        {
            return false;
        }
    }

    public async Task<EstadoSolicitudExterna?> ConsultarEstadoAsync(
        string folioExterno,
        CancellationToken cancellationToken = default)
    {
        var estado = await ConsultarSolicitudAsync(folioExterno, cancellationToken);
        if (estado is null)
        {
            return null;
        }

        var generico = estado.Estado.ToLowerInvariant() switch
        {
            CodigosBancoSangre.EstadoEntregada => EstadoSolicitud.Atendida,
            CodigosBancoSangre.EstadoRechazada or CodigosBancoSangre.EstadoCancelada => EstadoSolicitud.Rechazada,
            CodigosBancoSangre.EstadoRecibida or CodigosBancoSangre.EstadoEnRevision or CodigosBancoSangre.EstadoRequiereCorreccion => EstadoSolicitud.Pendiente,
            _ => EstadoSolicitud.Aceptada
        };

        return new EstadoSolicitudExterna(estado.Folio, generico, estado.Motivo, DateTimeOffset.UtcNow);
    }

    private static EstadoSolicitudExternaRegistro MapearEstadoRegistro(string? estado) => estado?.ToLowerInvariant() switch
    {
        CodigosBancoSangre.EstadoRechazada => EstadoSolicitudExternaRegistro.Rechazada,
        CodigosBancoSangre.EstadoCancelada => EstadoSolicitudExternaRegistro.Cancelada,
        CodigosBancoSangre.EstadoEntregada => EstadoSolicitudExternaRegistro.Atendida,
        _ => EstadoSolicitudExternaRegistro.Enviada
    };

    private sealed record RespuestaSolicitudDto(string? Folio, string? Estado);

    private sealed record RespuestaAdicionalDto(string? Folio, string? FolioOriginal, string? Estado);

    private sealed record DetalleSolicitudDto(
        string? Folio,
        string? FolioOriginal,
        string? Estado,
        int? Solicitadas,
        int? Reservadas,
        int? Entregadas,
        int? PendientesDeEntrega,
        int? Canceladas,
        string? Motivo);

    private sealed record DisponibilidadDto(string? Componente, int Disponibles, DateTimeOffset? ConsultadoEn);
}
