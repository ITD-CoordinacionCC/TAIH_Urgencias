using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Serializers;
using MongoDB.Driver;

namespace Urgencias.Infrastructure.Persistencia;

/// <summary>
/// Contexto de MongoDB que aplica la separación CQRS a nivel de réplicas:
/// - Escrituras (Commands): siempre van al nodo Primario con WriteConcern seguro.
/// - Lecturas (Queries): se reparten hacia los nodos Secundarios (SecondaryPreferred).
/// </summary>
public sealed class UrgenciasMongoContext
{
    private static readonly object LockSerializadores = new();
    private static bool _serializadoresRegistrados;

    private readonly IMongoDatabase _database;

    public UrgenciasMongoContext(IMongoClient client, IOptions<MongoOpciones> opciones)
    {
        RegistrarSerializadoresGlobales();
        _database = client.GetDatabase(opciones.Value.DatabaseName);
    }

    /// <summary>
    /// Obtiene una colección configurada para Commands (escritura en el nodo primario).
    /// </summary>
    public IMongoCollection<T> ObtenerColeccionEscritura<T>(string nombreColeccion) =>
        _database
            .GetCollection<T>(nombreColeccion)
            .WithReadPreference(ReadPreference.Primary)
            .WithWriteConcern(WriteConcern.WMajority);

    /// <summary>
    /// Obtiene una colección configurada para Queries (lectura distribuida en réplicas secundarias).
    /// </summary>
    public IMongoCollection<T> ObtenerColeccionLectura<T>(string nombreColeccion) =>
        _database
            .GetCollection<T>(nombreColeccion)
            .WithReadPreference(ReadPreference.SecondaryPreferred);

    private static void RegistrarSerializadoresGlobales()
    {
        if (_serializadoresRegistrados)
        {
            return;
        }

        lock (LockSerializadores)
        {
            if (_serializadoresRegistrados)
            {
                return;
            }

            // Los pacientes e identificadores usan UUID estándar (RFC 4122).
            BsonSerializer.TryRegisterSerializer(new GuidSerializer(GuidRepresentation.Standard));
            _serializadoresRegistrados = true;
        }
    }
}
