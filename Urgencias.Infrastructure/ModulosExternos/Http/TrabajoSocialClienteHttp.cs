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
/// Cliente HTTP real de Trabajo Social (equipo 4) seleccionado cuando ModulosExternos:UsarSimulados = false.
/// [Suposición]: Las rutas (/api/externa/v1/...) son propuesta provisional hasta que Trabajo Social
/// publique su contrato definitivo; el mecanismo de token, timeout 5s, reintento y solicitudes_externas ya es definitivo.
/// </summary>
public sealed class TrabajoSocialClienteHttp : ClienteModuloExternoHttpBase, ITrabajoSocialCliente
{
    public TrabajoSocialClienteHttp(
        IHttpClientFactory httpClientFactory,
        IGestorTokenModuloExterno gestorToken,
        ISolicitudExternaRepositorio solicitudRepositorio,
        IOptionsMonitor<OpcionesModulosExternos> opciones,
        ILogger<TrabajoSocialClienteHttp> logger)
        : base(
            DepartamentoExterno.TrabajoSocial,
            httpClientFactory,
            gestorToken,
            solicitudRepositorio,
            opciones,
            logger)
    {
    }

    public async Task<IReadOnlyList<ConsultorioDisponibleDto>> ObtenerConsultoriosDisponiblesAsync(
        CancellationToken cancellationToken = default)
    {
        var lista = await ConsultarGetAsync<List<ConsultorioDisponibleDto>>(
            "/api/externa/v1/consultorios/disponibles",
            cancellationToken);

        return lista ?? [];
    }

    public async Task<ResultadoDerechohabienciaExterno> ValidarDerechohabienciaAsync(
        Guid pacienteUuid,
        CancellationToken cancellationToken = default)
    {
        var resultado = await ConsultarGetAsync<ResultadoDerechohabienciaExterno>(
            $"/api/externa/v1/derechohabiencia/{pacienteUuid:D}",
            cancellationToken);

        return resultado ?? new ResultadoDerechohabienciaExterno(
            pacienteUuid,
            EstadoDerechohabiencia.NoRegistrado,
            null,
            "Paciente no registrado en Trabajo Social.");
    }

    public async Task<AcuseNotificacionTrabajoSocial> EnviarNotificacionAsync(
        SolicitudNotificacionTrabajoSocial solicitud,
        CancellationToken cancellationToken = default)
    {
        var uidOrigen = Guid.NewGuid();
        var registro = new SolicitudExternaRegistro
        {
            ModuloOrigen = RolesUrgencias.CodigoModuloUrgencias,
            Modulo = DepartamentoExterno.TrabajoSocial,
            UidOrigen = uidOrigen,
            PacienteUuid = solicitud.PacienteUuid,
            FolioIngreso = solicitud.FolioIngreso,
            Estado = EstadoSolicitudExternaRegistro.Pendiente
        };

        var payload = new
        {
            moduloOrigen = RolesUrgencias.CodigoModuloUrgencias,
            uidOrigen,
            tipo = solicitud.Tipo.ToString(),
            pacienteUuid = solicitud.PacienteUuid,
            folioIngreso = solicitud.FolioIngreso,
            motivo = solicitud.Motivo,
            requiereAvisoMinisterioPublico = solicitud.RequiereAvisoMinisterioPublico,
            enviadoPor = solicitud.EnviadoPor
        };

        var (_, respuesta) = await EnviarConRegistroPrevioAsync<object, AcuseNotificacionTrabajoSocial>(
            registro,
            "/api/externa/v1/notificaciones",
            payload,
            r => (r.FolioNotificacion, EstadoSolicitudExternaRegistro.Enviada, "ENVIADA"),
            cancellationToken);

        return respuesta!;
    }
}
