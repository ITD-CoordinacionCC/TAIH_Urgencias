using MongoDB.Driver;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Infrastructure.Persistencia.Repositorios;

/// <summary>
/// Implementación MongoDB de la colección común "solicitudes_externas".
/// - Escrituras e idempotencia: nodo Primario.
/// - Consultas de tablero/seguimiento: nodos Secundarios (SecondaryPreferred).
/// - Todos los filtros son fuertemente tipados (sin JSON concatenado).
/// </summary>
public sealed class SolicitudExternaRepositorio : ISolicitudExternaRepositorio
{
    private const string NombreColeccion = "solicitudes_externas";

    private readonly IMongoCollection<SolicitudExternaRegistro> _coleccionEscritura;
    private readonly IMongoCollection<SolicitudExternaRegistro> _coleccionLectura;
    private static int _indicesInicializados;

    public SolicitudExternaRepositorio(UrgenciasMongoContext context)
    {
        _coleccionEscritura = context.ObtenerColeccionEscritura<SolicitudExternaRegistro>(NombreColeccion);
        _coleccionLectura = context.ObtenerColeccionLectura<SolicitudExternaRegistro>(NombreColeccion);
    }

    public async Task<SolicitudExternaRegistro> ObtenerOCrearAntesDeEnviarAsync(
        SolicitudExternaRegistro registro,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(registro);
        await AsegurarIndicesUnaVezAsync(cancellationToken);

        // La verificación de idempotencia siempre consulta el Primario para evitar carreras entre réplicas.
        var filtro = Builders<SolicitudExternaRegistro>.Filter.And(
            Builders<SolicitudExternaRegistro>.Filter.Eq(s => s.Modulo, registro.Modulo),
            Builders<SolicitudExternaRegistro>.Filter.Eq(s => s.UidOrigen, registro.UidOrigen));

        var existente = await _coleccionEscritura.Find(filtro).FirstOrDefaultAsync(cancellationToken);
        if (existente is not null)
        {
            return existente;
        }

        try
        {
            await _coleccionEscritura.InsertOneAsync(registro, cancellationToken: cancellationToken);
            return registro;
        }
        catch (MongoWriteException ex) when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            // Otra réplica insertó exactamente el mismo (Modulo, UidOrigen) al mismo tiempo.
            var concurrente = await _coleccionEscritura.Find(filtro).FirstOrDefaultAsync(cancellationToken);
            return concurrente ?? registro;
        }
    }

    public Task RegistrarResultadoEnvioAsync(
        Guid id,
        string? folioExterno,
        EstadoSolicitudExternaRegistro nuevoEstado,
        string? estadoExternoOriginal,
        string? ultimoError,
        DateTimeOffset fechaIntentoUtc,
        CancellationToken cancellationToken = default)
    {
        var filtro = Builders<SolicitudExternaRegistro>.Filter.Eq(s => s.Id, id);
        var actualizacion = Builders<SolicitudExternaRegistro>.Update
            .Set(s => s.Estado, nuevoEstado)
            .Set(s => s.EstadoExternoOriginal, estadoExternoOriginal)
            .Set(s => s.UltimoError, ultimoError)
            .Set(s => s.FechaUltimoIntentoUtc, fechaIntentoUtc)
            .Inc(s => s.Intentos, 1);

        if (!string.IsNullOrWhiteSpace(folioExterno))
        {
            actualizacion = actualizacion.Set(s => s.FolioExterno, folioExterno);
        }

        return _coleccionEscritura.UpdateOneAsync(filtro, actualizacion, cancellationToken: cancellationToken);
    }

    public Task ActualizarConsultaEstadoAsync(
        Guid id,
        EstadoSolicitudExternaRegistro nuevoEstado,
        string? estadoExternoOriginal,
        DateTimeOffset fechaConsultaUtc,
        CancellationToken cancellationToken = default)
    {
        var filtro = Builders<SolicitudExternaRegistro>.Filter.Eq(s => s.Id, id);
        var actualizacion = Builders<SolicitudExternaRegistro>.Update
            .Set(s => s.Estado, nuevoEstado)
            .Set(s => s.EstadoExternoOriginal, estadoExternoOriginal)
            .Set(s => s.FechaUltimaConsultaUtc, fechaConsultaUtc);

        return _coleccionEscritura.UpdateOneAsync(filtro, actualizacion, cancellationToken: cancellationToken);
    }

    public async Task<SolicitudExternaRegistro?> ObtenerPorUidOrigenAsync(
        DepartamentoExterno modulo,
        Guid uidOrigen,
        CancellationToken cancellationToken = default)
    {
        var filtro = Builders<SolicitudExternaRegistro>.Filter.And(
            Builders<SolicitudExternaRegistro>.Filter.Eq(s => s.Modulo, modulo),
            Builders<SolicitudExternaRegistro>.Filter.Eq(s => s.UidOrigen, uidOrigen));

        return await _coleccionEscritura.Find(filtro).FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<SolicitudExternaRegistro?> ObtenerPorFolioExternoAsync(
        DepartamentoExterno modulo,
        string folioExterno,
        CancellationToken cancellationToken = default)
    {
        var filtro = Builders<SolicitudExternaRegistro>.Filter.And(
            Builders<SolicitudExternaRegistro>.Filter.Eq(s => s.Modulo, modulo),
            Builders<SolicitudExternaRegistro>.Filter.Eq(s => s.FolioExterno, folioExterno));

        return await _coleccionLectura.Find(filtro).FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<SolicitudExternaRegistro>> ListarPorFolioIngresoAsync(
        string folioIngreso,
        CancellationToken cancellationToken = default)
    {
        var filtro = Builders<SolicitudExternaRegistro>.Filter.Eq(s => s.FolioIngreso, folioIngreso);
        var orden = Builders<SolicitudExternaRegistro>.Sort.Descending(s => s.FechaCreacionUtc);

        return await _coleccionLectura
            .Find(filtro)
            .Sort(orden)
            .ToListAsync(cancellationToken);
    }

    private async Task AsegurarIndicesUnaVezAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.CompareExchange(ref _indicesInicializados, 1, 0) != 0)
        {
            return;
        }

        try
        {
            var indiceIdempotencia = new CreateIndexModel<SolicitudExternaRegistro>(
                Builders<SolicitudExternaRegistro>.IndexKeys
                    .Ascending(s => s.Modulo)
                    .Ascending(s => s.UidOrigen),
                new CreateIndexOptions { Name = "ux_modulo_uid_origen", Unique = true });

            var indiceFolioIngreso = new CreateIndexModel<SolicitudExternaRegistro>(
                Builders<SolicitudExternaRegistro>.IndexKeys
                    .Ascending(s => s.FolioIngreso)
                    .Descending(s => s.FechaCreacionUtc),
                new CreateIndexOptions { Name = "ix_folio_ingreso" });

            await _coleccionEscritura.Indexes.CreateManyAsync(
                [indiceIdempotencia, indiceFolioIngreso],
                cancellationToken);
        }
        catch
        {
            // Permitir reintentar la creación de índices si falló transitoriamente al arranque.
            Interlocked.Exchange(ref _indicesInicializados, 0);
            throw;
        }
    }
}
