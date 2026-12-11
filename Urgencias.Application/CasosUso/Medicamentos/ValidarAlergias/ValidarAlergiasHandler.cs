using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.Repositorios;

namespace Urgencias.Application.CasosUso.Medicamentos.ValidarAlergias;

public sealed class ValidarAlergiasHandler
    : IRequestHandler<ValidarAlergiasQuery, Resultado<ValidarAlergiasResponse>>
{
    private readonly IIngresoUrgenciasRepositorio _ingresos;
    private readonly IExpedienteClinicoCliente _expediente;

    public ValidarAlergiasHandler(
        IIngresoUrgenciasRepositorio ingresos,
        IExpedienteClinicoCliente expediente)
    {
        _ingresos = ingresos;
        _expediente = expediente;
    }

    public async Task<Resultado<ValidarAlergiasResponse>> Handle(
        ValidarAlergiasQuery request,
        CancellationToken cancellationToken)
    {
        var folio = request.Folio.Trim();
        var medicamento = request.Medicamento.Trim();

        // Consulta: se lee de los secundarios.
        var ingreso = await _ingresos.ObtenerPorFolioLecturaAsync(folio, cancellationToken);

        if (ingreso is null)
        {
            return Resultado<ValidarAlergiasResponse>.Fallo(
                "FOLIO_NO_ENCONTRADO",
                $"No se encontró un ingreso con el folio '{folio}'.");
        }

        var pacienteUuid = ingreso.PacienteUuid != Guid.Empty
            ? ingreso.PacienteUuid
            : ingreso.PacienteUuidProvisional ?? Guid.Empty;

        var verificacion = await VerificacionAlergias.VerificarAsync(
            _expediente, pacienteUuid, [medicamento], cancellationToken);

        var aviso = verificacion.Aviso;
        if (verificacion.Coincidencias.Count > 0)
        {
            aviso = $"Posible alergia a: {string.Join(", ", verificacion.Coincidencias)}. Revisa antes de prescribir.";
        }

        return Resultado<ValidarAlergiasResponse>.Ok(new ValidarAlergiasResponse(
            ingreso.Folio,
            medicamento,
            verificacion.Verificado,
            verificacion.Alergias,
            verificacion.Coincidencias,
            aviso));
    }
}
