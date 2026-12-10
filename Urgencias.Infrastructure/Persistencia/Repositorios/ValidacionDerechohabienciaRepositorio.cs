using MongoDB.Driver;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;

namespace Urgencias.Infrastructure.Persistencia.Repositorios;

/// <summary>
/// Repositorio MongoDB de validaciones de derechohabiencia.
/// Usa filtros fuertemente tipados (Builders&lt;T&gt;.Filter) para evitar inyección NoSQL.
/// </summary>
public sealed class ValidacionDerechohabienciaRepositorio : IValidacionDerechohabienciaRepositorio
{
    private const string NombreColeccion = "validaciones_derechohabiencia";

    private readonly IMongoCollection<ValidacionDerechohabiencia> _coleccionEscritura;
    private readonly IMongoCollection<ValidacionDerechohabiencia> _coleccionLectura;

    public ValidacionDerechohabienciaRepositorio(UrgenciasMongoContext context)
    {
        _coleccionEscritura = context.ObtenerColeccionEscritura<ValidacionDerechohabiencia>(NombreColeccion);
        _coleccionLectura = context.ObtenerColeccionLectura<ValidacionDerechohabiencia>(NombreColeccion);
    }

    public Task GuardarAsync(ValidacionDerechohabiencia validacion, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(validacion);
        return _coleccionEscritura.InsertOneAsync(validacion, cancellationToken: cancellationToken);
    }

    public async Task<ValidacionDerechohabiencia?> ObtenerUltimaPorPacienteAsync(
        Guid pacienteUuid,
        CancellationToken cancellationToken = default)
    {
        var filtro = Builders<ValidacionDerechohabiencia>.Filter.Eq(v => v.PacienteUuid, pacienteUuid);
        var orden = Builders<ValidacionDerechohabiencia>.Sort.Descending(v => v.FechaValidacionUtc);

        return await _coleccionLectura
            .Find(filtro)
            .Sort(orden)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
