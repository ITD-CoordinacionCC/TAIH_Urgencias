using Microsoft.AspNetCore.DataProtection;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Urgencias.Web.Despliegue;

/// <summary>
/// Ajustes para correr 3 réplicas de la API detrás de nginx (Persona C).
/// </summary>
public static class DespliegueExtensions
{
    public const string RutaSalud = "/salud";

    /// <summary>
    /// Las cookies de sesión y de CSRF van cifradas con llaves de Data Protection.
    /// Si cada réplica tuviera las suyas, un formulario abierto en la réplica 1 fallaría al enviarse a la 2.
    /// En Docker las 3 réplicas comparten la carpeta "DataProtection:RutaLlaves" (un volumen).
    /// </summary>
    public static IServiceCollection AgregarLlavesCompartidas(this IServiceCollection services, IConfiguration configuration)
    {
        var dataProtection = services.AddDataProtection().SetApplicationName("TAIH-Urgencias");

        var ruta = configuration["DataProtection:RutaLlaves"];
        if (!string.IsNullOrWhiteSpace(ruta))
        {
            dataProtection.PersistKeysToFileSystem(new DirectoryInfo(ruta));
        }

        return services;
    }

    /// <summary>
    /// GET /salud (sin token): 200 si la réplica responde y llega a MongoDB, 503 si no.
    /// Dice qué réplica contestó, para mostrar en la demo que nginx reparte la carga.
    /// No devuelve datos de pacientes ni detalles del error.
    /// </summary>
    public static IEndpointRouteBuilder MapearSalud(this IEndpointRouteBuilder app)
    {
        app.MapGet(RutaSalud, async (IMongoClient mongo, CancellationToken cancellationToken) =>
        {
            var replica = Environment.MachineName;

            try
            {
                using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                limite.CancelAfter(TimeSpan.FromSeconds(2));

                await mongo.GetDatabase("admin").RunCommandAsync<BsonDocument>(
                    new BsonDocument("ping", 1),
                    cancellationToken: limite.Token);

                return Results.Ok(new { estado = "ok", replica });
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested &&
                                       ex is MongoException or TimeoutException or OperationCanceledException)
            {
                return Results.Json(new { estado = "sin_base_de_datos", replica }, statusCode: StatusCodes.Status503ServiceUnavailable);
            }
        })
        .AllowAnonymous()
        .ExcludeFromDescription();

        return app;
    }
}
