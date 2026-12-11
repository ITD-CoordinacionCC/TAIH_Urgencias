using MongoDB.Bson;
using MongoDB.Driver;
using Urgencias.Infrastructure.Persistencia.Repositorios;
using Xunit;

namespace Urgencias.Tests.Infraestructura;

/// <summary>
/// CatalogoCie10Repositorio contra el MongoDB real de Docker: carga del catálogo incluido,
/// índice de texto en español y búsqueda por código o por palabras.
/// Sin MongoDB de Docker cada prueba termina sin fallar (ver MongoDockerFixture).
/// </summary>
public sealed class CatalogoCie10RepositorioIntegrationTests : IClassFixture<MongoDockerFixture>
{
    private const string ColeccionCatalogo = "catalogo_cie10";

    private readonly MongoDockerFixture _mongo;

    public CatalogoCie10RepositorioIntegrationTests(MongoDockerFixture mongo)
    {
        _mongo = mongo;
    }

    [Fact]
    public async Task ObtenerPorCodigo_AceptaConYSinPuntoYNoBuscaCodigosVacios()
    {
        if (_mongo.Contexto is not { } contexto)
        {
            return;
        }

        var repo = new CatalogoCie10Repositorio(contexto);

        var conPunto = await repo.ObtenerPorCodigoAsync("I21.9");
        var sinPunto = await repo.ObtenerPorCodigoAsync("i219");

        Assert.NotNull(conPunto);
        Assert.Contains("Infarto", conPunto.Descripcion);
        Assert.Equal(conPunto.Id, sinPunto?.Id);
        Assert.Null(await repo.ObtenerPorCodigoAsync("   "));
    }

    [Fact]
    public async Task Buscar_PorInicioDeCodigo_DevuelveSoloEsosCodigos()
    {
        if (_mongo.Contexto is not { } contexto)
        {
            return;
        }

        var resultados = await new CatalogoCie10Repositorio(contexto).BuscarAsync("J45", 10);

        Assert.Contains(resultados, d => d.Id == "J459");
        Assert.All(resultados, d => Assert.StartsWith("J45", d.Id));
    }

    [Fact]
    public async Task Buscar_PorPalabra_UsaElIndiceDeTextoYRespetaElLimite()
    {
        if (_mongo.Contexto is not { } contexto)
        {
            return;
        }

        var repo = new CatalogoCie10Repositorio(contexto);

        Assert.Contains(await repo.BuscarAsync("infarto", 10), d => d.Id == "I219");
        Assert.InRange((await repo.BuscarAsync("infarto", 1)).Count, 0, 1);

        using var cursor = await contexto
            .ObtenerColeccionEscritura<BsonDocument>(ColeccionCatalogo)
            .Indexes.ListAsync();
        var indices = (await cursor.ToListAsync()).Select(i => i["name"].AsString).ToList();
        Assert.Contains("tx_descripcion", indices);
    }
}
