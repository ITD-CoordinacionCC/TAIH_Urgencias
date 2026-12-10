using MediatR;
using Urgencias.Application.CasosUso.Recepcion.NotificarTrabajoSocial;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Recepcion.RegistrarPacienteNoIdentificado;

public sealed class RegistrarPacienteNoIdentificadoHandler
    : IRequestHandler<RegistrarPacienteNoIdentificadoCommand, Resultado<RegistrarPacienteNoIdentificadoResponse>>
{
    private readonly IIngresoUrgenciasRepositorio _ingresoRepositorio;
    private readonly IExpedienteClinicoCliente _expedienteCliente;
    private readonly IUsuarioActual _usuarioActual;
    private readonly ISender _sender;

    public RegistrarPacienteNoIdentificadoHandler(
        IIngresoUrgenciasRepositorio ingresoRepositorio,
        IExpedienteClinicoCliente expedienteCliente,
        IUsuarioActual usuarioActual,
        ISender sender)
    {
        _ingresoRepositorio = ingresoRepositorio;
        _expedienteCliente = expedienteCliente;
        _usuarioActual = usuarioActual;
        _sender = sender;
    }

    public async Task<Resultado<RegistrarPacienteNoIdentificadoResponse>> Handle(
        RegistrarPacienteNoIdentificadoCommand request,
        CancellationToken cancellationToken)
    {
        var ahora = DateTimeOffset.UtcNow;
        // Regla CONTRATO-HOSPITAL.md: todos los folios de Urgencias empiezan con "URG-".
        var folioProvisional = $"URG-PROV-{ahora:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";

        // 1. Obtener UUID provisional en Expediente Clínico para que Quirófano, Banco y Farmacia puedan operar.
        var uuidProvisional = await _expedienteCliente.RegistrarPacienteProvisionalAsync(
            new SolicitudPacienteProvisional(
                folioProvisional,
                request.DescripcionFisica.Trim(),
                request.SexoAparente?.Trim(),
                request.EdadEstimadaAnios),
            cancellationToken);

        // 2. Avisar a Trabajo Social (CU06)
        var resultadoAviso = await _sender.Send(
            new NotificarTrabajoSocialCommand(
                TipoNotificacionTrabajoSocial.PacienteNoIdentificado,
                uuidProvisional,
                folioProvisional,
                $"Ingreso de paciente no identificado. Descripción: {request.DescripcionFisica.Trim()}"),
            cancellationToken);

        var ingreso = new IngresoUrgencias
        {
            Folio = folioProvisional,
            PacienteUuid = uuidProvisional,
            PacienteUuidProvisional = uuidProvisional,
            EsNoIdentificado = true,
            NombrePaciente = "No identificado",
            EdadPacienteAnios = request.EdadEstimadaAnios,
            DescripcionFisica = request.DescripcionFisica.Trim(),
            HoraLlegadaUtc = ahora,
            MotivoConsulta = request.MotivoConsulta.Trim(),
            FormaLlegada = request.FormaLlegada,
            TipoDerechohabiente = TipoDerechohabiente.NoIdentificado,
            Estado = EstadoIngresoUrgencias.EnEsperaDeTriage,
            FolioNotificacionTrabajoSocial = resultadoAviso.Valor?.FolioNotificacion,
            RegistradoPor = _usuarioActual.UsuarioId,
            FechaCreacionUtc = ahora
        };

        await _ingresoRepositorio.GuardarAsync(ingreso, cancellationToken);

        var respuesta = new RegistrarPacienteNoIdentificadoResponse(
            ingreso.Id,
            ingreso.Folio,
            ingreso.PacienteUuid,
            ingreso.Estado,
            ingreso.HoraLlegadaUtc,
            ingreso.FolioNotificacionTrabajoSocial);

        return Resultado<RegistrarPacienteNoIdentificadoResponse>.Ok(respuesta);
    }
}
