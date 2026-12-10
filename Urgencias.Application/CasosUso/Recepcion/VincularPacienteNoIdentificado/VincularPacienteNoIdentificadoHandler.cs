using MediatR;
using Urgencias.Application.CasosUso.Recepcion.ValidarDerechohabiencia;
using Urgencias.Application.Comun;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Recepcion.VincularPacienteNoIdentificado;

public sealed class VincularPacienteNoIdentificadoHandler
    : IRequestHandler<VincularPacienteNoIdentificadoCommand, Resultado<VincularPacienteNoIdentificadoResponse>>
{
    private readonly IIngresoUrgenciasRepositorio _ingresoRepositorio;
    private readonly IExpedienteClinicoCliente _expedienteCliente;
    private readonly ISender _sender;

    public VincularPacienteNoIdentificadoHandler(
        IIngresoUrgenciasRepositorio ingresoRepositorio,
        IExpedienteClinicoCliente expedienteCliente,
        ISender sender)
    {
        _ingresoRepositorio = ingresoRepositorio;
        _expedienteCliente = expedienteCliente;
        _sender = sender;
    }

    public async Task<Resultado<VincularPacienteNoIdentificadoResponse>> Handle(
        VincularPacienteNoIdentificadoCommand request,
        CancellationToken cancellationToken)
    {
        var folio = request.FolioProvisional.Trim();

        // 1. Buscar el folio provisional en Primario
        var ingreso = await _ingresoRepositorio.ObtenerPorFolioAsync(folio, cancellationToken);
        if (ingreso is null)
        {
            return Resultado<VincularPacienteNoIdentificadoResponse>.Fallo(
                "FOLIO_NO_ENCONTRADO",
                $"No existe un ingreso registrado con el folio '{folio}'.");
        }

        if (!ingreso.EstaActivo)
        {
            return Resultado<VincularPacienteNoIdentificadoResponse>.Fallo(
                "INGRESO_NO_ACTIVO",
                "No es posible vincular un folio que ya fue egresado.");
        }

        if (!ingreso.EsNoIdentificado)
        {
            return Resultado<VincularPacienteNoIdentificadoResponse>.Fallo(
                "INGRESO_YA_VINCULADO",
                "El folio indicado ya corresponde a un paciente identificado.");
        }

        // 2. Verificar que el paciente real no tenga otro ingreso activo duplicado
        var tieneOtroIngresoActivo = await _ingresoRepositorio.ExisteIngresoActivoPorPacienteAsync(
            request.PacienteUuidReal,
            cancellationToken);

        if (tieneOtroIngresoActivo)
        {
            return Resultado<VincularPacienteNoIdentificadoResponse>.Fallo(
                "INGRESO_ACTIVO_DUPLICADO",
                "El paciente real ya tiene otro ingreso activo en Urgencias.");
        }

        // 3. Consultar datos reales en Expediente Clínico
        var pacienteReal = await _expedienteCliente.BuscarPacientePorUuidAsync(
            request.PacienteUuidReal,
            cancellationToken);

        if (pacienteReal is null)
        {
            return Resultado<VincularPacienteNoIdentificadoResponse>.Fallo(
                "PACIENTE_NO_ENCONTRADO_EN_EXPEDIENTE",
                "El UUID real del paciente no existe en Expediente Clínico.");
        }

        // 4. Vincular el UUID provisional con el UUID real en Expediente Clínico
        var uuidProvisional = ingreso.PacienteUuidProvisional ?? ingreso.PacienteUuid;
        await _expedienteCliente.VincularPacienteProvisionalAsync(
            uuidProvisional,
            request.PacienteUuidReal,
            cancellationToken);

        // 5. Regla confirmada: lanzar CU02 para validar derechohabiencia (guarda resultado y dispara CU06 en rechazos)
        var resultadoCU02 = await _sender.Send(
            new ValidarDerechohabienciaCommand(
                request.PacienteUuidReal,
                ObservacionesMotivoRechazo: $"Vinculación posterior de paciente no identificado (folio {folio})."),
            cancellationToken);

        var detalleCU02 = resultadoCU02.Valor;
        var estadoDerechohabiencia = detalleCU02?.Estado ?? EstadoDerechohabiencia.NoRegistrado;
        var ahora = DateTimeOffset.UtcNow;

        // [Suposición]: Al tratarse de un paciente que ya ingresó a Urgencias como no identificado,
        // siempre actualizamos su identidad real en el folio y devolvemos el dictamen de CU02
        // (incluyendo el folio de aviso a Trabajo Social si resultó Vencido o NoRegistrado).
        ingreso.PacienteUuidProvisional = uuidProvisional;
        ingreso.PacienteUuid = request.PacienteUuidReal;
        ingreso.EsNoIdentificado = false;
        ingreso.NombrePaciente = pacienteReal.NombreCompleto;
        ingreso.EdadPacienteAnios = pacienteReal.EdadAnios;
        ingreso.EstaEmbarazada = pacienteReal.EstaEmbarazada;
        ingreso.GrupoSanguineo = pacienteReal.GrupoSanguineo;
        ingreso.FactorRh = pacienteReal.FactorRh;
        ingreso.TipoDerechohabiente = request.TipoDerechohabiente;
        ingreso.ValidacionDerechohabienciaId = detalleCU02?.ValidacionId;
        ingreso.FechaVinculacionUtc = ahora;

        if (!string.IsNullOrWhiteSpace(request.ResponsableNombre))
        {
            ingreso.ResponsableNombre = request.ResponsableNombre.Trim();
            ingreso.ResponsableTelefono = request.ResponsableTelefono?.Trim();
            ingreso.ResponsableParentesco = request.ResponsableParentesco?.Trim();
        }

        if (!string.IsNullOrWhiteSpace(detalleCU02?.FolioNotificacionTrabajoSocial))
        {
            ingreso.FolioNotificacionTrabajoSocial = detalleCU02.FolioNotificacionTrabajoSocial;
        }

        await _ingresoRepositorio.ActualizarAsync(ingreso, cancellationToken);

        var respuesta = new VincularPacienteNoIdentificadoResponse(
            ingreso.Folio,
            uuidProvisional,
            ingreso.PacienteUuid,
            ingreso.NombrePaciente,
            ingreso.EdadPacienteAnios,
            ingreso.EstaEmbarazada,
            estadoDerechohabiencia,
            DerechohabienciaVigente: resultadoCU02.Exito,
            FolioNotificacionRechazo: detalleCU02?.FolioNotificacionTrabajoSocial,
            ahora);

        return Resultado<VincularPacienteNoIdentificadoResponse>.Ok(respuesta);
    }
}
