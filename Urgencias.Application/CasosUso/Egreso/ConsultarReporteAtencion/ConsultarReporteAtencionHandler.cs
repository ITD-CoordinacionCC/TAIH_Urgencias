using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;

namespace Urgencias.Application.CasosUso.Egreso.ConsultarReporteAtencion;

public sealed class ConsultarReporteAtencionHandler
    : IRequestHandler<ConsultarReporteAtencionQuery, Resultado<ReporteAtencionConEnvioDto>>
{
    private readonly IIngresoUrgenciasRepositorio _ingresoRepositorio;

    public ConsultarReporteAtencionHandler(IIngresoUrgenciasRepositorio ingresoRepositorio)
    {
        _ingresoRepositorio = ingresoRepositorio;
    }

    public async Task<Resultado<ReporteAtencionConEnvioDto>> Handle(
        ConsultarReporteAtencionQuery request,
        CancellationToken cancellationToken)
    {
        var folio = request.Folio.Trim();
        var ingreso = await _ingresoRepositorio.ObtenerPorFolioLecturaAsync(folio, cancellationToken);

        if (ingreso is null)
        {
            return Resultado<ReporteAtencionConEnvioDto>.Fallo(
                "FOLIO_NO_ENCONTRADO",
                $"No se encontró un ingreso con el folio '{folio}'.");
        }

        if (ingreso.Egreso is not { } egreso)
        {
            return Resultado<ReporteAtencionConEnvioDto>.Fallo(
                "INGRESO_NO_EGRESADO",
                "El reporte de atención se genera al egresar al paciente (CU26).");
        }

        return Resultado<ReporteAtencionConEnvioDto>.Ok(new ReporteAtencionConEnvioDto(
            ReporteAtencionMapeo.Construir(ingreso),
            ingreso.NombrePaciente,
            egreso.MedicoNombre,
            egreso.EstadoEnvioReporte,
            egreso.FolioDocumentoExpediente,
            egreso.MotivoRechazoReporte,
            egreso.FechaUltimoEnvioUtc));
    }
}
