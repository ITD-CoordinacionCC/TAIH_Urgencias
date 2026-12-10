using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Valoracion.RegistrarNotaInicial;

public sealed class RegistrarNotaInicialHandler
    : IRequestHandler<RegistrarNotaInicialCommand, Resultado<RegistrarNotaInicialResponse>>
{
    private readonly IIngresoUrgenciasRepositorio _ingresoRepositorio;
    private readonly IRegistroClinicoRepositorio _registroClinicoRepositorio;
    private readonly IUsuarioActual _usuarioActual;

    public RegistrarNotaInicialHandler(
        IIngresoUrgenciasRepositorio ingresoRepositorio,
        IRegistroClinicoRepositorio registroClinicoRepositorio,
        IUsuarioActual usuarioActual)
    {
        _ingresoRepositorio = ingresoRepositorio;
        _registroClinicoRepositorio = registroClinicoRepositorio;
        _usuarioActual = usuarioActual;
    }

    public async Task<Resultado<RegistrarNotaInicialResponse>> Handle(
        RegistrarNotaInicialCommand request,
        CancellationToken cancellationToken)
    {
        var folio = request.Folio.Trim();

        // Validación dentro de un comando: se lee del Primario.
        var ingreso = await _ingresoRepositorio.ObtenerPorFolioAsync(folio, cancellationToken);

        if (ingreso is null)
        {
            return Resultado<RegistrarNotaInicialResponse>.Fallo(
                "FOLIO_NO_ENCONTRADO",
                $"No se encontró un ingreso con el folio '{folio}'.");
        }

        if (!ingreso.EstaActivo)
        {
            return Resultado<RegistrarNotaInicialResponse>.Fallo(
                "INGRESO_NO_ACTIVO",
                "No es posible registrar la nota inicial de un folio que ya fue egresado.");
        }

        if (ingreso.Estado != EstadoIngresoUrgencias.EnAtencion)
        {
            return Resultado<RegistrarNotaInicialResponse>.Fallo(
                "VALORACION_NO_INICIADA",
                "Primero se debe iniciar la valoración médica del paciente (CU11).");
        }

        if (ingreso.NotaInicial is not null)
        {
            return Resultado<RegistrarNotaInicialResponse>.Fallo(
                "NOTA_INICIAL_YA_REGISTRADA",
                "Este folio ya tiene nota inicial. Las correcciones se registran en una nota de evolución.");
        }

        // La NOM-004 pide los diagnósticos en la nota inicial, y Expediente necesita saber cuál es el principal.
        if (!ingreso.Diagnosticos.Exists(d => d.Tipo == TipoDiagnostico.Principal))
        {
            return Resultado<RegistrarNotaInicialResponse>.Fallo(
                "DIAGNOSTICO_REQUERIDO",
                "Registra el diagnóstico principal (CU13) antes de la nota inicial.");
        }

        var ultimosSignos = ingreso.SignosVitales.MaxBy(s => s.FechaRegistroUtc);

        var nota = new NotaInicialUrgencias
        {
            MotivoAtencion = ingreso.MotivoConsulta,
            SignosVitales = ultimosSignos,
            ResumenInterrogatorio = request.ResumenInterrogatorio.Trim(),
            ExploracionFisica = request.ExploracionFisica.Trim(),
            EstadoMental = request.EstadoMental?.Trim(),
            ResultadosEstudios = request.ResultadosEstudios?.Trim(),
            Diagnosticos = [.. ingreso.Diagnosticos],
            PlanTratamiento = request.PlanTratamiento.Trim(),
            Pronostico = request.Pronostico.Trim(),
            RegistradoPor = _usuarioActual.UsuarioId,
            MedicoNombre = _usuarioActual.Nombre,
            PersonalUuid = _usuarioActual.PersonalUuid,
            FechaRegistroUtc = DateTimeOffset.UtcNow
        };

        var guardada = await _registroClinicoRepositorio.RegistrarNotaInicialAsync(ingreso.Id, nota, cancellationToken);

        if (!guardada)
        {
            return Resultado<RegistrarNotaInicialResponse>.Fallo(
                "NOTA_INICIAL_YA_REGISTRADA",
                "Otro médico registró la nota inicial de este folio al mismo tiempo, o el folio cambió de estado.");
        }

        var respuesta = new RegistrarNotaInicialResponse(
            nota.Id,
            ingreso.Folio,
            nota.MotivoAtencion,
            nota.Diagnosticos.Select(d => d.CodigoCie10).Distinct().ToList(),
            nota.SignosVitales is not null,
            nota.FechaRegistroUtc);

        return Resultado<RegistrarNotaInicialResponse>.Ok(respuesta);
    }
}
