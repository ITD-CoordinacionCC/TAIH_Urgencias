namespace Urgencias.Infrastructure.Persistencia;

/// <summary>
/// Configuración de conexión a MongoDB (Replica Set de 3 nodos definido en docker-compose.yml).
/// </summary>
public sealed class MongoOpciones
{
    public const string Seccion = "MongoDb";

    public string ConnectionString { get; set; } =
        "mongodb://127.0.0.1:27017,127.0.0.1:27018,127.0.0.1:27019/?replicaSet=rs0";

    public string DatabaseName { get; set; } = "urgencias_issste";
}
