using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Atencion.RegistrarNotaEvolucion;

public sealed class RegistrarNotaEvolucionHandler
    : IRequestHandler<RegistrarNotaEvolucionCommand, Resultado<RegistrarNotaEvolucionResponse>>
{
    private readonly IIngresoUrgenciasRepositorio _ingresoRepositorio;
    private readonly IRegistroClinicoRepositorio _registroClinicoRepositorio;
    private readonly IUsuarioActual _usuarioActual;

    public RegistrarNotaEvolucionHandler(
        IIngresoUrgenciasRepositorio ingresoRepositorio,
        IRegistroClinicoRepositorio registroClinicoRepositorio,
        IUsuarioActual usuarioActual)
    {
        _ingresoRepositorio = ingresoRepositorio;
        _registroClinicoRepositorio = registroClinicoRepositorio;
        _usuarioActual = usuarioActual;
    }

    public async Task<Resultado<RegistrarNotaEvolucionResponse>> Handle(
        RegistrarNotaEvolucionCommand request,
        CancellationToken cancellationToken)
    {
        var folio = request.Folio.Trim();

        // Validación dentro de un comando: se lee del Primario.
        var ingreso = await _ingresoRepositorio.ObtenerPorFolioAsync(folio, cancellationToken);

        if (ingreso is null)
        {
            return Resultado<RegistrarNotaEvolucionResponse>.Fallo(
                "FOLIO_NO_ENCONTRADO",
                $"No se encontró un ingreso con el folio '{folio}'.");
        }

        if (!ingreso.EstaActivo)
        {
            return Resultado<RegistrarNotaEvolucionResponse>.Fallo(
                "INGRESO_NO_ACTIVO",
                "No es posible registrar notas en un folio que ya fue egresado.");
        }

        if (ingreso.Estado != EstadoIngresoUrgencias.EnAtencion)
        {
            return Resultado<RegistrarNotaEvolucionResponse>.Fallo(
                "VALORACION_NO_INICIADA",
                "Primero se debe iniciar la valoración médica del paciente (CU11).");
        }

        if (ingreso.NotaInicial is null)
        {
            return Resultado<RegistrarNotaEvolucionResponse>.Fallo(
                "NOTA_INICIAL_REQUERIDA",
                "Registra la nota inicial (CU12) antes de la primera nota de evolución.");
        }

        var nota = new NotaEvolucion
        {
            Evolucion = request.Evolucion.Trim(),
            SignosVitales = ingreso.SignosVitales.MaxBy(s => s.FechaRegistroUtc),
            ResultadosEstudios = string.IsNullOrWhiteSpace(request.ResultadosEstudios) ? null : request.ResultadosEstudios.Trim(),
            Diagnosticos = [.. ingreso.Diagnosticos],
            PlanTratamiento = request.PlanTratamiento.Trim(),
            Pronostico = request.Pronostico.Trim(),
            RegistradoPor = _usuarioActual.UsuarioId,
            MedicoNombre = _usuarioActual.Nombre,
            PersonalUuid = _usuarioActual.PersonalUuid,
            FechaRegistroUtc = DateTimeOffset.UtcNow
        };

        var guardada = await _registroClinicoRepositorio.AgregarNotaEvolucionAsync(ingreso.Id, nota, cancellationToken);

        if (!guardada)
        {
            return Resultado<RegistrarNotaEvolucionResponse>.Fallo(
                "INGRESO_NO_ACTIVO",
                "El folio cambió de estado mientras se guardaba la nota (por ejemplo, ya fue egresado).");
        }

        return Resultado<RegistrarNotaEvolucionResponse>.Ok(new RegistrarNotaEvolucionResponse(
            nota.Id,
            ingreso.Folio,
            ingreso.NotasEvolucion.Count + 1,
            nota.Diagnosticos.Select(d => d.CodigoCie10).Distinct().ToList(),
            nota.SignosVitales is not null,
            nota.FechaRegistroUtc));
    }
}
