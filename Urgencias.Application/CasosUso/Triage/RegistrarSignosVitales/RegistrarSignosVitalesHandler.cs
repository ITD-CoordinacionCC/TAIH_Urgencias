using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;

namespace Urgencias.Application.CasosUso.Triage.RegistrarSignosVitales;

public sealed class RegistrarSignosVitalesHandler
    : IRequestHandler<RegistrarSignosVitalesCommand, Resultado<RegistrarSignosVitalesResponse>>
{
    private readonly IIngresoUrgenciasRepositorio _ingresoRepositorio;
    private readonly IUsuarioActual _usuarioActual;

    public RegistrarSignosVitalesHandler(
        IIngresoUrgenciasRepositorio ingresoRepositorio,
        IUsuarioActual usuarioActual)
    {
        _ingresoRepositorio = ingresoRepositorio;
        _usuarioActual = usuarioActual;
    }

    public async Task<Resultado<RegistrarSignosVitalesResponse>> Handle(
        RegistrarSignosVitalesCommand request,
        CancellationToken cancellationToken)
    {
        var folio = request.Folio.Trim();
        var ingreso = await _ingresoRepositorio.ObtenerPorFolioAsync(folio, cancellationToken);

        if (ingreso is null)
        {
            return Resultado<RegistrarSignosVitalesResponse>.Fallo(
                "FOLIO_NO_ENCONTRADO",
                $"No se encontró un ingreso con el folio '{folio}'.");
        }

        if (!ingreso.EstaActivo)
        {
            return Resultado<RegistrarSignosVitalesResponse>.Fallo(
                "INGRESO_NO_ACTIVO",
                "No es posible registrar signos vitales en un folio que ya fue egresado.");
        }

        var registro = new RegistroSignosVitales
        {
            PresionSistolicaMmHg = request.PresionSistolicaMmHg,
            PresionDiastolicaMmHg = request.PresionDiastolicaMmHg,
            FrecuenciaCardiacaLpm = request.FrecuenciaCardiacaLpm,
            FrecuenciaRespiratoriaRpm = request.FrecuenciaRespiratoriaRpm,
            TemperaturaCelsius = request.TemperaturaCelsius,
            SaturacionOxigenoPorcentaje = request.SaturacionOxigenoPorcentaje,
            GlucosaMgDl = request.GlucosaMgDl,
            EscalaDolorEva = request.EscalaDolorEva,
            EscalaGlasgow = request.EscalaGlasgow,
            Observaciones = request.Observaciones?.Trim(),
            RegistradoPor = _usuarioActual.UsuarioId,
            FechaRegistroUtc = DateTimeOffset.UtcNow
        };

        ingreso.SignosVitales.Add(registro);
        await _ingresoRepositorio.ActualizarAsync(ingreso, cancellationToken);

        var respuesta = new RegistrarSignosVitalesResponse(
            registro.Id,
            ingreso.Folio,
            ingreso.SignosVitales.Count,
            registro.FechaRegistroUtc);

        return Resultado<RegistrarSignosVitalesResponse>.Ok(respuesta);
    }
}
