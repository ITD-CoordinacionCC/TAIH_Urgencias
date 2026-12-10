using MediatR;
using Urgencias.Application.CasosUso.Recepcion.NotificarTrabajoSocial;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Recepcion.ValidarDerechohabiencia;

public sealed class ValidarDerechohabienciaHandler
    : IRequestHandler<ValidarDerechohabienciaCommand, Resultado<ValidarDerechohabienciaResponse>>
{
    private readonly ITrabajoSocialCliente _trabajoSocialCliente;
    private readonly IValidacionDerechohabienciaRepositorio _repositorio;
    private readonly IUsuarioActual _usuarioActual;
    private readonly ISender _sender;

    public ValidarDerechohabienciaHandler(
        ITrabajoSocialCliente trabajoSocialCliente,
        IValidacionDerechohabienciaRepositorio repositorio,
        IUsuarioActual usuarioActual,
        ISender sender)
    {
        _trabajoSocialCliente = trabajoSocialCliente;
        _repositorio = repositorio;
        _usuarioActual = usuarioActual;
        _sender = sender;
    }

    public async Task<Resultado<ValidarDerechohabienciaResponse>> Handle(
        ValidarDerechohabienciaCommand request,
        CancellationToken cancellationToken)
    {
        var consultaExterna = await _trabajoSocialCliente.ValidarDerechohabienciaAsync(
            request.PacienteUuid,
            cancellationToken);

        string? motivoRechazo = null;
        string? folioNotificacion = null;

        if (consultaExterna.Estado != EstadoDerechohabiencia.Vigente)
        {
            motivoRechazo = ConstruirMotivoRechazo(consultaExterna.Estado, consultaExterna.MotivoDetalle, request.ObservacionesMotivoRechazo);

            // Regla de negocio: al rechazar se lanza CU06 para enviar informe con el motivo a Trabajo Social.
            var resultadoNotificacion = await _sender.Send(
                new NotificarTrabajoSocialCommand(
                    TipoNotificacionTrabajoSocial.RechazoDerechohabiencia,
                    request.PacienteUuid,
                    FolioIngreso: null,
                    Motivo: motivoRechazo,
                    RequiereAvisoMinisterioPublico: false),
                cancellationToken);

            folioNotificacion = resultadoNotificacion.Valor?.FolioNotificacion;
        }

        var registro = new ValidacionDerechohabiencia
        {
            PacienteUuid = request.PacienteUuid,
            Estado = consultaExterna.Estado,
            TipoDerechohabiente = consultaExterna.TipoDerechohabiente,
            MotivoRechazo = motivoRechazo,
            FolioNotificacionTrabajoSocial = folioNotificacion,
            ValidadoPor = _usuarioActual.UsuarioId,
            FechaValidacionUtc = DateTimeOffset.UtcNow
        };

        // Se guarda siempre el resultado en MongoDB (Primario), tanto vigentes como rechazos.
        await _repositorio.GuardarAsync(registro, cancellationToken);

        var respuesta = new ValidarDerechohabienciaResponse(
            registro.Id,
            registro.PacienteUuid,
            registro.Estado,
            registro.IngresoPermitido,
            registro.TipoDerechohabiente,
            registro.MotivoRechazo,
            registro.FolioNotificacionTrabajoSocial,
            registro.FechaValidacionUtc);

        return registro.IngresoPermitido
            ? Resultado<ValidarDerechohabienciaResponse>.Ok(respuesta)
            : Resultado<ValidarDerechohabienciaResponse>.Fallo(
                "DERECHOHABIENCIA_RECHAZADA",
                motivoRechazo ?? "Derechohabiencia no vigente.",
                respuesta);
    }

    private static string ConstruirMotivoRechazo(
        EstadoDerechohabiencia estado,
        string? motivoExterno,
        string? observaciones)
    {
        var baseMotivo = !string.IsNullOrWhiteSpace(motivoExterno)
            ? motivoExterno.Trim()
            : $"Ingreso rechazado por estado de derechohabiencia: {estado}.";

        return string.IsNullOrWhiteSpace(observaciones)
            ? baseMotivo
            : $"{baseMotivo} Observaciones: {observaciones.Trim()}";
    }
}
