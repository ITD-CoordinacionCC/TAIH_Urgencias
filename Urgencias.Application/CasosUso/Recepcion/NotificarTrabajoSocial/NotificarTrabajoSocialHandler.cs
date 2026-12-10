using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Recepcion.NotificarTrabajoSocial;

public sealed class NotificarTrabajoSocialHandler
    : IRequestHandler<NotificarTrabajoSocialCommand, Resultado<NotificarTrabajoSocialResponse>>
{
    private readonly ITrabajoSocialCliente _trabajoSocialCliente;
    private readonly INotificacionTrabajoSocialRepositorio _repositorio;
    private readonly ISolicitudExternaRepositorio _solicitudExternaRepositorio;
    private readonly IUsuarioActual _usuarioActual;

    public NotificarTrabajoSocialHandler(
        ITrabajoSocialCliente trabajoSocialCliente,
        INotificacionTrabajoSocialRepositorio repositorio,
        ISolicitudExternaRepositorio solicitudExternaRepositorio,
        IUsuarioActual usuarioActual)
    {
        _trabajoSocialCliente = trabajoSocialCliente;
        _repositorio = repositorio;
        _solicitudExternaRepositorio = solicitudExternaRepositorio;
        _usuarioActual = usuarioActual;
    }

    public async Task<Resultado<NotificarTrabajoSocialResponse>> Handle(
        NotificarTrabajoSocialCommand request,
        CancellationToken cancellationToken)
    {
        var uidOrigen = Guid.NewGuid();

        // Regla del contrato (Trabajo Social): guardar en "solicitudes_externas" ANTES de enviar.
        var registroExterno = await _solicitudExternaRepositorio.ObtenerOCrearAntesDeEnviarAsync(
            new SolicitudExternaRegistro
            {
                ModuloOrigen = RolesUrgencias.CodigoModuloUrgencias,
                Modulo = DepartamentoExterno.TrabajoSocial,
                UidOrigen = uidOrigen,
                PacienteUuid = request.PacienteUuid,
                FolioIngreso = request.FolioIngreso,
                Estado = EstadoSolicitudExternaRegistro.Pendiente
            },
            cancellationToken);

        var solicitud = new SolicitudNotificacionTrabajoSocial(
            request.Tipo,
            request.PacienteUuid,
            request.FolioIngreso,
            request.Motivo.Trim(),
            request.RequiereAvisoMinisterioPublico,
            _usuarioActual.UsuarioId);

        AcuseNotificacionTrabajoSocial acuse;
        try
        {
            acuse = await _trabajoSocialCliente.EnviarNotificacionAsync(solicitud, cancellationToken);

            await _solicitudExternaRepositorio.RegistrarResultadoEnvioAsync(
                registroExterno.Id,
                acuse.FolioNotificacion,
                EstadoSolicitudExternaRegistro.Enviada,
                "ENVIADA",
                ultimoError: null,
                fechaIntentoUtc: DateTimeOffset.UtcNow,
                cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TimeoutException or TaskCanceledException)
        {
            await _solicitudExternaRepositorio.RegistrarResultadoEnvioAsync(
                registroExterno.Id,
                folioExterno: null,
                EstadoSolicitudExternaRegistro.Pendiente,
                estadoExternoOriginal: null,
                ultimoError: ex.Message,
                fechaIntentoUtc: DateTimeOffset.UtcNow,
                cancellationToken);
            throw;
        }

        var entidad = new NotificacionTrabajoSocial
        {
            FolioNotificacion = acuse.FolioNotificacion,
            Tipo = request.Tipo,
            PacienteUuid = request.PacienteUuid,
            FolioIngreso = request.FolioIngreso,
            Motivo = request.Motivo.Trim(),
            RequiereAvisoMinisterioPublico = request.RequiereAvisoMinisterioPublico,
            EnviadoPor = _usuarioActual.UsuarioId,
            FechaEnvioUtc = acuse.FechaRecepcionUtc
        };

        await _repositorio.GuardarAsync(entidad, cancellationToken);

        var respuesta = new NotificarTrabajoSocialResponse(
            entidad.Id,
            entidad.FolioNotificacion,
            entidad.Tipo,
            entidad.RequiereAvisoMinisterioPublico,
            entidad.FechaEnvioUtc);

        return Resultado<NotificarTrabajoSocialResponse>.Ok(respuesta);
    }
}
