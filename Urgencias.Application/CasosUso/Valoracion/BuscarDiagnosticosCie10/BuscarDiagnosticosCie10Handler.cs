using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.Repositorios;

namespace Urgencias.Application.CasosUso.Valoracion.BuscarDiagnosticosCie10;

public sealed class BuscarDiagnosticosCie10Handler
    : IRequestHandler<BuscarDiagnosticosCie10Query, Resultado<IReadOnlyList<DiagnosticoCie10Dto>>>
{
    private const int LimiteResultados = 20;

    private readonly ICatalogoCie10Repositorio _catalogoCie10;

    public BuscarDiagnosticosCie10Handler(ICatalogoCie10Repositorio catalogoCie10)
    {
        _catalogoCie10 = catalogoCie10;
    }

    public async Task<Resultado<IReadOnlyList<DiagnosticoCie10Dto>>> Handle(
        BuscarDiagnosticosCie10Query request,
        CancellationToken cancellationToken)
    {
        var encontrados = await _catalogoCie10.BuscarAsync(request.Texto.Trim(), LimiteResultados, cancellationToken);

        IReadOnlyList<DiagnosticoCie10Dto> lista = encontrados
            .Select(d => new DiagnosticoCie10Dto(d.Codigo, d.Descripcion))
            .ToList();

        return Resultado<IReadOnlyList<DiagnosticoCie10Dto>>.Ok(lista);
    }
}