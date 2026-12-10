using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Comun;

namespace Urgencias.Application.CasosUso.Sangre.ConsultarDisponibilidadSangre;

public sealed class ConsultarDisponibilidadSangreHandler
    : IRequestHandler<ConsultarDisponibilidadSangreQuery, Resultado<DisponibilidadSangreResponse>>
{
    private readonly IIngresoUrgenciasRepositorio _ingresoRepositorio;
    private readonly IBancoDeSangreCliente _bancoDeSangre;

    public ConsultarDisponibilidadSangreHandler(
        IIngresoUrgenciasRepositorio ingresoRepositorio,
        IBancoDeSangreCliente bancoDeSangre)
    {
        _ingresoRepositorio = ingresoRepositorio;
        _bancoDeSangre = bancoDeSangre;
    }

    public async Task<Resultado<DisponibilidadSangreResponse>> Handle(
        ConsultarDisponibilidadSangreQuery request,
        CancellationToken cancellationToken)
    {
        var folio = request.Folio.Trim();

        // Consulta: se lee de los Secundarios.
        var ingreso = await _ingresoRepositorio.ObtenerPorFolioLecturaAsync(folio, cancellationToken);

        if (ingreso is null)
        {
            return Resultado<DisponibilidadSangreResponse>.Fallo(
                "FOLIO_NO_ENCONTRADO",
                $"No se encontró un ingreso con el folio '{folio}'.");
        }

        try
        {
            var disponible = await _bancoDeSangre.ConsultarDisponibilidadAsync(
                request.Componente, ingreso.GrupoSanguineo, ingreso.FactorRh, cancellationToken);

            return Resultado<DisponibilidadSangreResponse>.Ok(new DisponibilidadSangreResponse(
                ingreso.Folio,
                CodigosBancoSangre.DeComponente(request.Componente),
                ingreso.GrupoSanguineo,
                ingreso.FactorRh,
                disponible));
        }
        catch (Exception ex) when (FallosModuloExterno.EsFalloTransitorio(ex, cancellationToken))
        {
            return Resultado<DisponibilidadSangreResponse>.Fallo(
                "BANCO_NO_DISPONIBLE",
                "Banco de Sangre no respondió. Intenta más tarde.");
        }
    }
}
