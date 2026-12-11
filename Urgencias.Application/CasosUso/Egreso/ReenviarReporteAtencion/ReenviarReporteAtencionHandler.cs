using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;

namespace Urgencias.Application.CasosUso.Egreso.ReenviarReporteAtencion;

public sealed class ReenviarReporteAtencionHandler
    : IRequestHandler<ReenviarReporteAtencionCommand, Resultado<ReenviarReporteAtencionResponse>>
{
    private readonly IIngresoUrgenciasRepositorio _ingresoRepositorio;
    private readonly IRegistroClinicoRepositorio _registroClinicoRepositorio;
    private readonly IExpedienteReportesCliente _expediente;

    public ReenviarReporteAtencionHandler(
        IIngresoUrgenciasRepositorio ingresoRepositorio,
        IRegistroClinicoRepositorio registroClinicoRepositorio,
        IExpedienteReportesCliente expediente)
    {
        _ingresoRepositorio = ingresoRepositorio;
        _registroClinicoRepositorio = registroClinicoRepositorio;
        _expediente = expediente;
    }

    public async Task<Resultado<ReenviarReporteAtencionResponse>> Handle(
        ReenviarReporteAtencionCommand request,
        CancellationToken cancellationToken)
    {
        var folio = request.Folio.Trim();
        var ingreso = await _ingresoRepositorio.ObtenerPorFolioAsync(folio, cancellationToken);

        if (ingreso is null)
        {
            return Resultado<ReenviarReporteAtencionResponse>.Fallo(
                "FOLIO_NO_ENCONTRADO",
                $"No se encontró un ingreso con el folio '{folio}'.");
        }

        if (ingreso.Egreso is not { } egreso)
        {
            return Resultado<ReenviarReporteAtencionResponse>.Fallo(
                "INGRESO_NO_EGRESADO",
                "El reporte de atención se genera al egresar al paciente (CU26).");
        }

        if (egreso.EstadoEnvioReporte == EgresoUrgencias.EnvioEnviado)
        {
            return Resultado<ReenviarReporteAtencionResponse>.Fallo(
                "REPORTE_YA_ENVIADO",
                $"El reporte ya está en Expediente ({egreso.FolioDocumentoExpediente ?? "sin folio"}).");
        }

        var envio = await EnvioReporteAtencion.EnviarAsync(ingreso, _expediente, _registroClinicoRepositorio, cancellationToken);

        return Resultado<ReenviarReporteAtencionResponse>.Ok(new ReenviarReporteAtencionResponse(
            ingreso.Folio, envio.Estado, envio.FolioDocumento, envio.Motivo));
    }
}
