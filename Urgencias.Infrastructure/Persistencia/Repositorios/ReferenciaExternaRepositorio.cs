using MongoDB.Driver;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Infrastructure.Persistencia.Repositorios;

/// <summary>
/// Implementación MongoDB de "referencias_externas" (CU30 Consulta Externa).
/// Índice único sobre (ModuloOrigen, FolioReferencia) para idempotencia estricta entre réplicas.
/// </summary>
public sealed class ReferenciaExternaRepositorio : IReferenciaExternaRepositorio
{
    private const string NombreColeccion = "referencias_externas";

    private readonly IMongoCollection<ReferenciaExterna> _coleccionEscritura;
    private readonly IMongoCollection<ReferenciaExterna> _coleccionLectura;
    private static int _indicesInicializados;

    public ReferenciaExternaRepositorio(UrgenciasMongoContext context)
    {
        _coleccionEscritura = context.ObtenerColeccionEscritura<ReferenciaExterna>(NombreColeccion);
        _coleccionLectura = context.ObtenerColeccionLectura<ReferenciaExterna>(NombreColeccion);
    }

    public async Task<ReferenciaExterna?> ObtenerPorOrigenYFolioAsync(
        string moduloOrigen,
        string folioReferencia,
        CancellationToken cancellationToken = default)
    {
        var filtro = Builders<ReferenciaExterna>.Filter.And(
            Builders<ReferenciaExterna>.Filter.Eq(r => r.ModuloOrigen, moduloOrigen),
            Builders<ReferenciaExterna>.Filter.Eq(r => r.FolioReferencia, folioReferencia));

        return await _coleccionEscritura.Find(filtro).FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<(ReferenciaExterna Referencia, bool CreadaNueva)> CrearSiNoExisteAsync(
        ReferenciaExterna referencia,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(referencia);
        await AsegurarIndicesUnaVezAsync(cancellationToken);

        var existente = await ObtenerPorOrigenYFolioAsync(
            referencia.ModuloOrigen,
            referencia.FolioReferencia,
            cancellationToken);

        if (existente is not null)
        {
            return (existente, false);
        }

        try
        {
            await _coleccionEscritura.InsertOneAsync(referencia, cancellationToken: cancellationToken);
            return (referencia, true);
        }
        catch (MongoWriteException ex) when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            var concurrente = await ObtenerPorOrigenYFolioAsync(
                referencia.ModuloOrigen,
                referencia.FolioReferencia,
                cancellationToken);

            return (concurrente ?? referencia, false);
        }
    }

    public async Task<ReferenciaExterna?> ObtenerPorFolioSolicitudAsync(
        string folioSolicitud,
        CancellationToken cancellationToken = default)
    {
        var filtro = Builders<ReferenciaExterna>.Filter.Eq(r => r.FolioSolicitud, folioSolicitud);
        return await _coleccionLectura.Find(filtro).FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<ReferenciaExterna?> ObtenerPorFolioSolicitudEscrituraAsync(
        string folioSolicitud,
        CancellationToken cancellationToken = default)
    {
        var filtro = Builders<ReferenciaExterna>.Filter.Eq(r => r.FolioSolicitud, folioSolicitud);
        return await _coleccionEscritura.Find(filtro).FirstOrDefaultAsync(cancellationToken);
    }

    public Task ActualizarAsync(ReferenciaExterna referencia, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(referencia);
        var filtro = Builders<ReferenciaExterna>.Filter.Eq(r => r.Id, referencia.Id);
        return _coleccionEscritura.ReplaceOneAsync(filtro, referencia, cancellationToken: cancellationToken);
    }

    public async Task<IReadOnlyList<ReferenciaExterna>> ListarBandejaAsync(
        EstadoReferenciaExterna? estado = null,
        CancellationToken cancellationToken = default)
    {
        var filtro = estado.HasValue
            ? Builders<ReferenciaExterna>.Filter.Eq(r => r.Estado, estado.Value)
            : Builders<ReferenciaExterna>.Filter.Empty;

        var orden = Builders<ReferenciaExterna>.Sort.Descending(r => r.FechaRecepcionLocal);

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
            var indiceFolio = new CreateIndexModel<ReferenciaExterna>(
                Builders<ReferenciaExterna>.IndexKeys.Ascending(r => r.FolioSolicitud),
                new CreateIndexOptions { Name = "ux_folio_solicitud", Unique = true });

            var indiceIdempotencia = new CreateIndexModel<ReferenciaExterna>(
                Builders<ReferenciaExterna>.IndexKeys
                    .Ascending(r => r.ModuloOrigen)
                    .Ascending(r => r.FolioReferencia),
                new CreateIndexOptions { Name = "ux_origen_folio_referencia", Unique = true });

            await _coleccionEscritura.Indexes.CreateManyAsync(
                [indiceFolio, indiceIdempotencia],
                cancellationToken);
        }
        catch
        {
            Interlocked.Exchange(ref _indicesInicializados, 0);
            throw;
        }
    }
}
