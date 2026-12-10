using MediatR;
using Microsoft.Extensions.Logging;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Valoracion.IniciarValoracionMedica;

public sealed class IniciarValoracionMedicaHandler
    : IRequestHandler<IniciarValoracionMedicaCommand, Resultado<IniciarValoracionMedicaResponse>>
{
    private readonly IIngresoUrgenciasRepositorio _ingresoRepositorio;
    private readonly IRegistroClinicoRepositorio _registroClinicoRepositorio;
    private readonly IExpedienteClinicoCliente _expedienteCliente;
    private readonly IUsuarioActual _usuarioActual;
    private readonly ILogger<IniciarValoracionMedicaHandler> _logger;

    public IniciarValoracionMedicaHandler(
        IIngresoUrgenciasRepositorio ingresoRepositorio,
        IRegistroClinicoRepositorio registroClinicoRepositorio,
        IExpedienteClinicoCliente expedienteCliente,
        IUsuarioActual usuarioActual,
        ILogger<IniciarValoracionMedicaHandler> logger)
    {
        _ingresoRepositorio = ingresoRepositorio;
        _registroClinicoRepositorio = registroClinicoRepositorio;
        _expedienteCliente = expedienteCliente;
        _usuarioActual = usuarioActual;
        _logger = logger;
    }

    public async Task<Resultado<IniciarValoracionMedicaResponse>> Handle(
        IniciarValoracionMedicaCommand request,
        CancellationToken cancellationToken)
    {
        var folio = request.Folio.Trim();

        // Validación dentro de un comando: se lee del Primario.
        var ingreso = await _ingresoRepositorio.ObtenerPorFolioAsync(folio, cancellationToken);

        if (ingreso is null)
        {
            return Resultado<IniciarValoracionMedicaResponse>.Fallo(
                "FOLIO_NO_ENCONTRADO",
                $"No se encontró un ingreso con el folio '{folio}'.");
        }

        if (!ingreso.EstaActivo)
        {
            return Resultado<IniciarValoracionMedicaResponse>.Fallo(
                "INGRESO_NO_ACTIVO",
                "No es posible iniciar la valoración de un folio que ya fue egresado.");
        }

        if (ingreso.Estado == EstadoIngresoUrgencias.EnEsperaDeTriage)
        {
            return Resultado<IniciarValoracionMedicaResponse>.Fallo(
                "TRIAGE_PENDIENTE",
                "El paciente aún no ha sido clasificado en triage (CU08).");
        }

        if (ingreso.Estado == EstadoIngresoUrgencias.EnAtencion)
        {
            return Resultado<IniciarValoracionMedicaResponse>.Fallo(
                "VALORACION_YA_INICIADA",
                $"La valoración de este paciente ya fue iniciada por {ingreso.Valoracion?.MedicoNombre ?? "otro médico"}.");
        }

        // Si Expediente Clínico no responde, la valoración NO se detiene (la atención es prioritaria)
        // se marca que los antecedentes no se consultaron. CU18 vuelve a revisar alergias antes de prescribir.
        var expediente = await ConsultarExpedienteAsync(ingreso.PacienteUuid, cancellationToken);

        var valoracion = new ValoracionMedica
        {
            MedicoUsuarioId = _usuarioActual.UsuarioId,
            MedicoPersonalUuid = _usuarioActual.PersonalUuid,
            MedicoNombre = _usuarioActual.Nombre,
            FechaInicioUtc = DateTimeOffset.UtcNow,
            AntecedentesConsultados = expediente is not null
        };

        var iniciada = await _registroClinicoRepositorio.IniciarValoracionAsync(
            ingreso.Id,
            valoracion,
            expediente?.GrupoSanguineo,
            expediente?.FactorRh,
            cancellationToken);

        if (!iniciada)
        {
            return Resultado<IniciarValoracionMedicaResponse>.Fallo(
                "VALORACION_YA_INICIADA",
                "Otro médico inició la valoración de este paciente al mismo tiempo.");
        }

        var respuesta = new IniciarValoracionMedicaResponse(
            ingreso.Folio,
            EstadoIngresoUrgencias.EnAtencion,
            valoracion.MedicoNombre,
            valoracion.FechaInicioUtc,
            valoracion.AntecedentesConsultados,
            expediente?.Alergias ?? [],
            expediente?.AntecedentesCronicos ?? [],
            expediente?.GrupoSanguineo ?? ingreso.GrupoSanguineo,
            expediente?.FactorRh ?? ingreso.FactorRh);

        return Resultado<IniciarValoracionMedicaResponse>.Ok(respuesta);
    }

    private async Task<ExpedientePacienteDto?> ConsultarExpedienteAsync(
        Guid pacienteUuid,
        CancellationToken cancellationToken)
    {
        try
        {
            return await _expedienteCliente.BuscarPacientePorUuidAsync(pacienteUuid, cancellationToken);
        }
        catch (Exception ex) when ((ex is HttpRequestException or TimeoutException or TaskCanceledException)
                                   && !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(
                ex,
                "Expediente Clínico no respondió al iniciar la valoración del paciente {PacienteUuid}.",
                pacienteUuid);

            return null;
        }
    }
}