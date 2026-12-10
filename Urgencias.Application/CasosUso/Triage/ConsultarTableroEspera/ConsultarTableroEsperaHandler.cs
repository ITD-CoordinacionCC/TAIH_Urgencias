using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Triage.ConsultarTableroEspera;

public sealed class ConsultarTableroEsperaHandler
    : IRequestHandler<ConsultarTableroEsperaQuery, Resultado<IReadOnlyList<PacienteTableroDto>>>
{
    private readonly IIngresoUrgenciasRepositorio _ingresoRepositorio;
    private readonly TimeProvider _timeProvider;

    public ConsultarTableroEsperaHandler(
        IIngresoUrgenciasRepositorio ingresoRepositorio,
        TimeProvider? timeProvider = null)
    {
        _ingresoRepositorio = ingresoRepositorio;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<Resultado<IReadOnlyList<PacienteTableroDto>>> Handle(
        ConsultarTableroEsperaQuery request,
        CancellationToken cancellationToken)
    {
        var activos = await _ingresoRepositorio.ListarActivosAsync(request.Estado, cancellationToken);
        var ahora = _timeProvider.GetUtcNow();

        // Orden: 1) Prioridad más grave (Rojo=1 .. Azul=5; sin clasificar al final = 99)
        //        2) Mayor tiempo de espera primero (HoraLlegadaUtc más antigua primero)
        IReadOnlyList<PacienteTableroDto> tablero = activos
            .OrderBy(i => i.PrioridadActual.HasValue ? (int)i.PrioridadActual.Value : 99)
            .ThenBy(i => i.HoraLlegadaUtc)
            .Select(i => new PacienteTableroDto(
                i.Folio,
                i.PacienteUuid,
                i.NombrePaciente,
                i.EsNoIdentificado,
                i.PrioridadActual,
                i.UidTriageActual,
                i.AlertaRojaActiva,
                i.MotivoConsulta,
                i.ConsultorioAsignadoNombre,
                i.MedicoAsignadoNombre,
                i.Estado,
                FormatearEstado(i.Estado),
                i.HoraLlegadaUtc,
                Math.Max(0, (int)Math.Floor((ahora - i.HoraLlegadaUtc).TotalMinutes))))
            .ToList();

        return Resultado<IReadOnlyList<PacienteTableroDto>>.Ok(tablero);
    }

    private static string FormatearEstado(EstadoIngresoUrgencias estado) => estado switch
    {
        EstadoIngresoUrgencias.EnEsperaDeTriage => "En espera de triage",
        EstadoIngresoUrgencias.EnEsperaDeAtencion => "En espera de atención",
        EstadoIngresoUrgencias.EnAtencion => "En atención",
        EstadoIngresoUrgencias.Egresado => "Egresado",
        _ => estado.ToString()
    };
}
