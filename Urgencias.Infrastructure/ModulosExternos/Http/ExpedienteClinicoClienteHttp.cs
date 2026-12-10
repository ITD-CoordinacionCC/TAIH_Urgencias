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
/// Cliente HTTP real de Expediente Clínico (equipo 9) seleccionado cuando ModulosExternos:UsarSimulados = false.
/// [Suposición]: Las rutas (/api/externa/v1/pacientes/...) son propuesta provisional hasta que Expediente
/// publique su contrato; hereda timeout de 5s, renovación de token y lectura dual de errores.
/// </summary>
public sealed class ExpedienteClinicoClienteHttp : ClienteModuloExternoHttpBase, IExpedienteClinicoCliente
{
    public ExpedienteClinicoClienteHttp(
        IHttpClientFactory httpClientFactory,
        IGestorTokenModuloExterno gestorToken,
        ISolicitudExternaRepositorio solicitudRepositorio,
        IOptionsMonitor<OpcionesModulosExternos> opciones,
        ILogger<ExpedienteClinicoClienteHttp> logger)
        : base(
            DepartamentoExterno.ExpedienteClinico,
            httpClientFactory,
            gestorToken,
            solicitudRepositorio,
            opciones,
            logger)
    {
    }

    public Task<ExpedientePacienteDto?> BuscarPacientePorUuidAsync(
        Guid pacienteUuid,
        CancellationToken cancellationToken = default) =>
        ConsultarGetAsync<ExpedientePacienteDto>(
            $"/api/externa/v1/pacientes/{pacienteUuid:D}",
            cancellationToken);

    public async Task<IReadOnlyList<string>> ObtenerAlergiasAsync(
        Guid pacienteUuid,
        CancellationToken cancellationToken = default)
    {
        var paciente = await BuscarPacientePorUuidAsync(pacienteUuid, cancellationToken);
        return paciente?.Alergias ?? [];
    }

    public async Task<Guid> RegistrarPacienteProvisionalAsync(
        SolicitudPacienteProvisional solicitud,
        CancellationToken cancellationToken = default)
    {
        var uidOrigen = Guid.NewGuid();
        var registro = new SolicitudExternaRegistro
        {
            ModuloOrigen = RolesUrgencias.CodigoModuloUrgencias,
            Modulo = DepartamentoExterno.ExpedienteClinico,
            UidOrigen = uidOrigen,
            FolioIngreso = solicitud.FolioProvisional,
            Estado = EstadoSolicitudExternaRegistro.Pendiente
        };

        var payload = new
        {
            moduloOrigen = RolesUrgencias.CodigoModuloUrgencias,
            uidOrigen,
            folioProvisional = solicitud.FolioProvisional,
            descripcionFisica = solicitud.DescripcionFisica,
            sexoAparente = solicitud.SexoAparente,
            edadEstimadaAnios = solicitud.EdadEstimadaAnios
        };

        var (_, respuesta) = await EnviarConRegistroPrevioAsync<object, RespuestaProvisionalDto>(
            registro,
            "/api/externa/v1/pacientes/provisionales",
            payload,
            r => (r.PacienteUuid.ToString("D"), EstadoSolicitudExternaRegistro.Enviada, "CREADO"),
            cancellationToken);

        return respuesta!.PacienteUuid;
    }

    public async Task<bool> VincularPacienteProvisionalAsync(
        Guid pacienteUuidProvisional,
        Guid pacienteUuidReal,
        CancellationToken cancellationToken = default)
    {
        var uidOrigen = Guid.NewGuid();
        var registro = new SolicitudExternaRegistro
        {
            ModuloOrigen = RolesUrgencias.CodigoModuloUrgencias,
            Modulo = DepartamentoExterno.ExpedienteClinico,
            UidOrigen = uidOrigen,
            PacienteUuid = pacienteUuidReal,
            Estado = EstadoSolicitudExternaRegistro.Pendiente
        };

        var payload = new
        {
            moduloOrigen = RolesUrgencias.CodigoModuloUrgencias,
            uidOrigen,
            pacienteUuidProvisional,
            pacienteUuidReal
        };

        await EnviarConRegistroPrevioAsync<object, object>(
            registro,
            "/api/externa/v1/pacientes/vincular",
            payload,
            _ => (pacienteUuidReal.ToString("D"), EstadoSolicitudExternaRegistro.Enviada, "VINCULADO"),
            cancellationToken);

        return true;
    }

    private sealed record RespuestaProvisionalDto(Guid PacienteUuid);
}
