using MongoDB.Bson;
using MongoDB.Driver;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Urgencias.Infrastructure.Persistencia;
using Urgencias.Infrastructure.Persistencia.Repositorios;
using Xunit;

namespace Urgencias.Tests.Infraestructura;

/// <summary>
/// RequisicionInsumosRepositorio (CU21) contra el MongoDB real de Docker: índices, consultas por folio,
/// recepciones sin duplicar y acuse con el operador posicional "$".
/// Sin MongoDB de Docker cada prueba termina sin fallar (ver MongoDockerFixture).
/// </summary>
public sealed class RequisicionInsumosRepositorioIntegrationTests : IClassFixture<MongoDockerFixture>
{
    private const string Gasa = "INS-GASA-10";

    private readonly MongoDockerFixture _mongo;

    public RequisicionInsumosRepositorioIntegrationTests(MongoDockerFixture mongo)
    {
        _mongo = mongo;
    }

    private async Task<RequisicionInsumos> AgregarRequisicionAsync(RequisicionInsumosRepositorio repo)
    {
        var requisicion = new RequisicionInsumos
        {
            FolioIngreso = MongoDockerFixture.FolioPrueba("URG"),
            Prioridad = PrioridadInsumos.Urgente,
            Partidas = [new PartidaRequisicion { Clave = Gasa, Nombre = "Gasa", Unidad = "paquete", Solicitada = 10, Pendiente = 10 }],
            SolicitadoPor = "enf-prueba"
        };

        await repo.AgregarAsync(requisicion);
        _mongo.RegistrarRequisicion(requisicion.Id);
        return requisicion;
    }

    private static RecepcionInsumos Recepcion(string folioSalida) => new()
    {
        FolioSalida = folioSalida,
        RecibidoPor = "enf-prueba",
        Partidas = [new PartidaRecibida { Clave = Gasa, CantidadAceptada = 5 }]
    };

    [Fact]
    public async Task Agregar_CreaLosIndicesYSeEncuentraPorIdFolioDeAlmacenYFolioDeIngreso()
    {
        if (_mongo.Contexto is not { } contexto)
        {
            return;
        }

        var repo = new RequisicionInsumosRepositorio(contexto);
        var requisicion = await AgregarRequisicionAsync(repo);
        var folioAlmacen = MongoDockerFixture.FolioPrueba("ALM");

        Assert.True(await repo.RegistrarResultadoEnvioAsync(requisicion.Id, folioAlmacen, CodigosAlmacen.EstadoSolicitada));

        Assert.NotNull(await repo.ObtenerPorIdAsync(requisicion.Id));
        Assert.Equal(requisicion.Id, (await repo.ObtenerPorFolioAlmacenAsync(folioAlmacen))?.Id);
        var folioIngreso = requisicion.FolioIngreso;
        Assert.NotNull(folioIngreso);
        Assert.Equal(requisicion.Id, Assert.Single(await repo.ListarPorFolioIngresoAsync(folioIngreso)).Id);

        using var cursor = await contexto
            .ObtenerColeccionEscritura<BsonDocument>(MongoDockerFixture.ColeccionRequisiciones)
            .Indexes.ListAsync();
        var indices = (await cursor.ToListAsync()).Select(i => i["name"].AsString).ToList();
        Assert.Contains("ix_folio_almacen", indices);
        Assert.Contains("ix_folio_ingreso", indices);
    }

    [Fact]
    public async Task RegistrarResultadoEnvio_SinFolioNuevoConservaElAnterior()
    {
        if (_mongo.Contexto is not { } contexto)
        {
            return;
        }

        var repo = new RequisicionInsumosRepositorio(contexto);
        var requisicion = await AgregarRequisicionAsync(repo);
        var folioAlmacen = MongoDockerFixture.FolioPrueba("ALM");

        Assert.True(await repo.RegistrarResultadoEnvioAsync(requisicion.Id, folioAlmacen, CodigosAlmacen.EstadoSolicitada));
        Assert.True(await repo.RegistrarResultadoEnvioAsync(requisicion.Id, null, CodigosAlmacen.EstadoRechazada));
        Assert.False(await repo.RegistrarResultadoEnvioAsync(Guid.NewGuid(), "ALM-NO-EXISTE", CodigosAlmacen.EstadoSolicitada));

        var guardada = await repo.ObtenerPorIdAsync(requisicion.Id);
        Assert.NotNull(guardada);
        Assert.Equal(folioAlmacen, guardada.FolioAlmacen);
        Assert.Equal(CodigosAlmacen.EstadoRechazada, guardada.EstadoAlmacen);
    }

    [Fact]
    public async Task ActualizarSeguimiento_ReemplazaPartidasYComprobantes()
    {
        if (_mongo.Contexto is not { } contexto)
        {
            return;
        }

        var repo = new RequisicionInsumosRepositorio(contexto);
        var requisicion = await AgregarRequisicionAsync(repo);
        PartidaRequisicion[] partidas =
        [
            new PartidaRequisicion { Clave = Gasa, Nombre = "Gasa", Unidad = "paquete", Solicitada = 10, Despachada = 10, Entregada = 10 }
        ];

        Assert.True(await repo.ActualizarSeguimientoAsync(
            requisicion.Id, CodigosAlmacen.EstadoSurtida, partidas, ["SAL-PRUEBA-1"], DateTimeOffset.UtcNow));
        Assert.False(await repo.ActualizarSeguimientoAsync(
            Guid.NewGuid(), CodigosAlmacen.EstadoSurtida, partidas, [], DateTimeOffset.UtcNow));

        var guardada = await repo.ObtenerPorIdAsync(requisicion.Id);
        Assert.NotNull(guardada);
        Assert.Equal(CodigosAlmacen.EstadoSurtida, guardada.EstadoAlmacen);
        Assert.Equal(10, Assert.Single(guardada.Partidas).Entregada);
        Assert.Equal("SAL-PRUEBA-1", Assert.Single(guardada.Comprobantes));
        Assert.NotNull(guardada.FechaUltimaConsultaUtc);
    }

    [Fact]
    public async Task Recepciones_NoSeDuplicanYElAcuseSoloMarcaLaSalidaIndicada()
    {
        if (_mongo.Contexto is not { } contexto)
        {
            return;
        }

        var repo = new RequisicionInsumosRepositorio(contexto);
        var requisicion = await AgregarRequisicionAsync(repo);

        Assert.True(await repo.AgregarRecepcionAsync(requisicion.Id, Recepcion("SAL-PRUEBA-1")));
        // La misma salida otra vez (dos personas al mismo tiempo): no se guarda dos veces.
        Assert.False(await repo.AgregarRecepcionAsync(requisicion.Id, Recepcion("SAL-PRUEBA-1")));
        Assert.True(await repo.AgregarRecepcionAsync(requisicion.Id, Recepcion("SAL-PRUEBA-2")));

        Assert.True(await repo.MarcarAcuseRecepcionAsync(requisicion.Id, "SAL-PRUEBA-1", CodigosAlmacen.EstadoRecibida));
        Assert.False(await repo.MarcarAcuseRecepcionAsync(requisicion.Id, "SAL-NO-EXISTE", CodigosAlmacen.EstadoRecibida));

        var guardada = await repo.ObtenerPorIdAsync(requisicion.Id);
        Assert.NotNull(guardada);
        Assert.Equal(2, guardada.Recepciones.Count);
        Assert.True(guardada.Recepciones.Single(r => r.FolioSalida == "SAL-PRUEBA-1").AcuseEnviado);
        Assert.False(guardada.Recepciones.Single(r => r.FolioSalida == "SAL-PRUEBA-2").AcuseEnviado);
        Assert.Equal(CodigosAlmacen.EstadoRecibida, guardada.EstadoAlmacen);
    }
}
