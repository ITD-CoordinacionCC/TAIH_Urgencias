using System.Net.Sockets;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;
using Urgencias.Domain.Entidades;
using Urgencias.Infrastructure.Persistencia;
using Xunit;

namespace Urgencias.Tests.Infraestructura;

/// <summary>
/// Conecta las pruebas de repositorios con el MongoDB real de Docker (docker-compose.yml, réplica rs0).
/// Usa las mismas variables que MongoDbReplicaSetIntegrationTests: TEST_MONGODB_CONNECTION,
/// o MONGO_ROOT_USER y MONGO_ROOT_PASSWORD (las credenciales nunca van en el código).
/// Si MongoDB no está encendido, Contexto queda en null y cada prueba termina sin fallar,
/// para no romper CI, que no tiene Docker. Al final borra los documentos de prueba que se registraron.
/// </summary>
public sealed class MongoDockerFixture : IAsyncLifetime
{
    public const string BaseDatos = "urgencias_issste";
    public const string ColeccionIngresos = "ingresos_urgencias";
    public const string ColeccionRequisiciones = "requisiciones_insumos";

    private const string Host = "127.0.0.1";
    private const int Puerto = 27017;

    private readonly List<Guid> _ingresos = [];
    private readonly List<Guid> _requisiciones = [];
    private MongoClient? _cliente;

    /// <summary>Null cuando no hay MongoDB de Docker disponible.</summary>
    public UrgenciasMongoContext? Contexto { get; private set; }

    public void RegistrarIngreso(Guid id) => _ingresos.Add(id);

    public void RegistrarRequisicion(Guid id) => _requisiciones.Add(id);

    public async Task InitializeAsync()
    {
        if (!await PuertoAbiertoAsync())
        {
            return;
        }

        var cadena = ResolverCadena();
        var settings = MongoClientSettings.FromConnectionString(cadena);
        settings.ConnectTimeout = TimeSpan.FromSeconds(2);
        settings.ServerSelectionTimeout = TimeSpan.FromSeconds(2);
        var cliente = new MongoClient(settings);

        try
        {
            var baseDatos = cliente.GetDatabase(BaseDatos);
            await baseDatos.RunCommandAsync<BsonDocument>(new BsonDocument("ping", 1));

            // Listar colecciones sí pide autenticación: detecta credenciales faltantes.
            using var cursor = await baseDatos.ListCollectionNamesAsync();
            await cursor.MoveNextAsync();
        }
        catch (Exception ex) when (ex is MongoException or TimeoutException)
        {
            cliente.Dispose();
            return;
        }

        _cliente = cliente;
        Contexto = new UrgenciasMongoContext(
            cliente,
            Options.Create(new MongoOpciones { ConnectionString = cadena, DatabaseName = BaseDatos }));
    }

    public async Task DisposeAsync()
    {
        if (Contexto is not null)
        {
            if (_ingresos.Count > 0)
            {
                await Contexto.ObtenerColeccionEscritura<IngresoUrgencias>(ColeccionIngresos)
                    .DeleteManyAsync(Builders<IngresoUrgencias>.Filter.In(i => i.Id, _ingresos));
            }

            if (_requisiciones.Count > 0)
            {
                await Contexto.ObtenerColeccionEscritura<RequisicionInsumos>(ColeccionRequisiciones)
                    .DeleteManyAsync(Builders<RequisicionInsumos>.Filter.In(r => r.Id, _requisiciones));
            }
        }

        _cliente?.Dispose();
    }

    /// <summary>Folio de prueba único, reconocible si llegara a quedarse en la base.</summary>
    public static string FolioPrueba(string prefijo) =>
        $"{prefijo}-PRUEBA-{Guid.NewGuid().ToString("N")[..12].ToUpperInvariant()}";

    private static string ResolverCadena()
    {
        var explicita = Environment.GetEnvironmentVariable("TEST_MONGODB_CONNECTION");
        if (!string.IsNullOrWhiteSpace(explicita))
        {
            return explicita;
        }

        var usuario = Environment.GetEnvironmentVariable("MONGO_ROOT_USER");
        var contrasena = Environment.GetEnvironmentVariable("MONGO_ROOT_PASSWORD");
        if (!string.IsNullOrWhiteSpace(usuario) && !string.IsNullOrWhiteSpace(contrasena))
        {
            return $"mongodb://{Uri.EscapeDataString(usuario)}:{Uri.EscapeDataString(contrasena)}@{Host}:{Puerto}/?directConnection=true&authSource=admin";
        }

        return $"mongodb://{Host}:{Puerto}/?directConnection=true";
    }

    private static async Task<bool> PuertoAbiertoAsync()
    {
        using var tcp = new TcpClient();
        using var limite = new CancellationTokenSource(TimeSpan.FromMilliseconds(400));

        try
        {
            await tcp.ConnectAsync(Host, Puerto, limite.Token);
            return tcp.Connected;
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException)
        {
            return false;
        }
    }
}
