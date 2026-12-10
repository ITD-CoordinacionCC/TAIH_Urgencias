using MediatR;
using Urgencias.Application.CasosUso.Recepcion.NotificarTrabajoSocial;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Recepcion.RegistrarIngresoUrgencias;

public sealed class RegistrarIngresoUrgenciasHandler
    : IRequestHandler<RegistrarIngresoUrgenciasCommand, Resultado<RegistrarIngresoUrgenciasResponse>>
{
    private readonly IIngresoUrgenciasRepositorio _ingresoRepositorio;
    private readonly IValidacionDerechohabienciaRepositorio _validacionRepositorio;
    private readonly IExpedienteClinicoCliente _expedienteCliente;
    private readonly IUsuarioActual _usuarioActual;
    private readonly ISender _sender;

    public RegistrarIngresoUrgenciasHandler(
        IIngresoUrgenciasRepositorio ingresoRepositorio,
        IValidacionDerechohabienciaRepositorio validacionRepositorio,
        IExpedienteClinicoCliente expedienteCliente,
        IUsuarioActual usuarioActual,
        ISender sender)
    {
        _ingresoRepositorio = ingresoRepositorio;
        _validacionRepositorio = validacionRepositorio;
        _expedienteCliente = expedienteCliente;
        _usuarioActual = usuarioActual;
        _sender = sender;
    }

    public async Task<Resultado<RegistrarIngresoUrgenciasResponse>> Handle(
        RegistrarIngresoUrgenciasCommand request,
        CancellationToken cancellationToken)
    {
        // 1. Evitar ingresos activos duplicados para el mismo paciente
        var yaTieneIngresoActivo = await _ingresoRepositorio.ExisteIngresoActivoPorPacienteAsync(
            request.PacienteUuid,
            cancellationToken);

        if (yaTieneIngresoActivo)
        {
            return Resultado<RegistrarIngresoUrgenciasResponse>.Fallo(
                "INGRESO_ACTIVO_DUPLICADO",
                "El paciente ya cuenta con un ingreso activo en el servicio de Urgencias.");
        }

        // 2. Verificar que CU02 haya resultado Vigente
        var ultimaValidacion = await _validacionRepositorio.ObtenerUltimaPorPacienteAsync(
            request.PacienteUuid,
            cancellationToken);

        if (ultimaValidacion is null || !ultimaValidacion.IngresoPermitido)
        {
            return Resultado<RegistrarIngresoUrgenciasResponse>.Fallo(
                "DERECHOHABIENCIA_NO_VIGENTE",
                "No es posible registrar el ingreso: se requiere una validación de derechohabiencia Vigente (CU02).");
        }

        // 3. Buscar paciente por UUID en Expediente Clínico (trae nombre, edad y embarazo para CU24)
        var paciente = await _expedienteCliente.BuscarPacientePorUuidAsync(
            request.PacienteUuid,
            cancellationToken);

        if (paciente is null)
        {
            return Resultado<RegistrarIngresoUrgenciasResponse>.Fallo(
                "PACIENTE_NO_ENCONTRADO_EN_EXPEDIENTE",
                "El UUID del paciente no fue encontrado en Expediente Clínico.");
        }

        var ahora = DateTimeOffset.UtcNow;
        var folio = $"URG-{ahora:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";

        // 4. Si llega sin responsable, avisar a Trabajo Social (CU06)
        string? folioNotificacion = null;
        if (string.IsNullOrWhiteSpace(request.ResponsableNombre))
        {
            var aviso = await _sender.Send(
                new NotificarTrabajoSocialCommand(
                    TipoNotificacionTrabajoSocial.PacienteSinResponsable,
                    request.PacienteUuid,
                    folio,
                    "Paciente ingresado a Urgencias sin responsable acompañante registrado."),
                cancellationToken);

            folioNotificacion = aviso.Valor?.FolioNotificacion;
        }

        var ingreso = new IngresoUrgencias
        {
            Folio = folio,
            PacienteUuid = request.PacienteUuid,
            EsNoIdentificado = false,
            NombrePaciente = paciente.NombreCompleto,
            EdadPacienteAnios = paciente.EdadAnios,
            EstaEmbarazada = paciente.EstaEmbarazada,
            GrupoSanguineo = paciente.GrupoSanguineo,
            FactorRh = paciente.FactorRh,
            HoraLlegadaUtc = ahora,
            MotivoConsulta = request.MotivoConsulta.Trim(),
            FormaLlegada = request.FormaLlegada,
            TipoDerechohabiente = request.TipoDerechohabiente,
            ResponsableNombre = request.ResponsableNombre?.Trim(),
            ResponsableTelefono = request.ResponsableTelefono?.Trim(),
            ResponsableParentesco = request.ResponsableParentesco?.Trim(),
            Estado = EstadoIngresoUrgencias.EnEsperaDeTriage,
            ValidacionDerechohabienciaId = ultimaValidacion.Id,
            FolioNotificacionTrabajoSocial = folioNotificacion,
            RegistradoPor = _usuarioActual.UsuarioId,
            FechaCreacionUtc = ahora
        };

        await _ingresoRepositorio.GuardarAsync(ingreso, cancellationToken);

        var respuesta = new RegistrarIngresoUrgenciasResponse(
            ingreso.Id,
            ingreso.Folio,
            ingreso.PacienteUuid,
            ingreso.NombrePaciente,
            ingreso.EdadPacienteAnios,
            ingreso.EstaEmbarazada,
            ingreso.Estado,
            ingreso.HoraLlegadaUtc,
            ingreso.FolioNotificacionTrabajoSocial);

        return Resultado<RegistrarIngresoUrgenciasResponse>.Ok(respuesta);
    }
}
