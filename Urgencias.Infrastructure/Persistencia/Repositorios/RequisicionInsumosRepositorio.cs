using MongoDB.Driver;
using MongoDB.Driver.Linq;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;

namespace Urgencias.Infrastructure.Persistencia.Repositorios;

/// <summary>
/// Implementación MongoDB de "requisiciones_insumos" (CU21).
/// Escrituras atómicas en el Primario; índices por folio de Almacén y por folio de ingreso.
/// </summary>
public sealed class RequisicionInsumosRepositorio : IRequisicionInsumosRepositorio
{
    private const string NombreColeccion = "requisiciones_insumos";

    private readonly IMongoCollection<RequisicionInsumos> _coleccionEscritura;
    private static int _indicesInicializados;

    public RequisicionInsumosRepositorio(UrgenciasMongoContext context)
    {
        _coleccionEscritura = context.ObtenerColeccionEscritura<RequisicionInsumos>(NombreColeccion);
    }

    public async Task AgregarAsync(RequisicionInsumos requisicion, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(requisicion);
        await AsegurarIndicesUnaVezAsync(cancellationToken);
        await _coleccionEscritura.InsertOneAsync(requisicion, cancellationToken: cancellationToken);
    }

    public async Task<RequisicionInsumos?> ObtenerPorIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        await _coleccionEscritura.Find(r => r.Id == id).FirstOrDefaultAsync(cancellationToken);

    public async Task<RequisicionInsumos?> ObtenerPorFolioAlmacenAsync(
        string folioAlmacen,
        CancellationToken cancellationToken = default) =>
        await _coleccionEscritura.Find(r => r.FolioAlmacen == folioAlmacen).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<RequisicionInsumos>> ListarPorFolioIngresoAsync(
        string folioIngreso,
        CancellationToken cancellationToken = default) =>
        await _coleccionEscritura.Find(r => r.FolioIngreso == folioIngreso).ToListAsync(cancellationToken);

    public async Task<bool> RegistrarResultadoEnvioAsync(
        Guid id,
        string? folioAlmacen,
        string estadoAlmacen,
        CancellationToken cancellationToken = default)
    {
        var actualizacion = Builders<RequisicionInsumos>.Update.Set(r => r.EstadoAlmacen, estadoAlmacen);

        if (!string.IsNullOrWhiteSpace(folioAlmacen))
        {
            actualizacion = actualizacion.Set(r => r.FolioAlmacen, folioAlmacen);
        }

        var resultado = await _coleccionEscritura.UpdateOneAsync(
            Builders<RequisicionInsumos>.Filter.Eq(r => r.Id, id), actualizacion, cancellationToken: cancellationToken);
        return resultado.MatchedCount > 0;
    }

    public async Task<bool> ActualizarSeguimientoAsync(
        Guid id,
        string estadoAlmacen,
        IReadOnlyList<PartidaRequisicion> partidas,
        IReadOnlyList<string> comprobantes,
        DateTimeOffset fechaConsultaUtc,
        CancellationToken cancellationToken = default)
    {
        var actualizacion = Builders<RequisicionInsumos>.Update
            .Set(r => r.EstadoAlmacen, estadoAlmacen)
            .Set(r => r.Partidas, partidas.ToList())
            .Set(r => r.Comprobantes, comprobantes.ToList())
            .Set(r => r.FechaUltimaConsultaUtc, fechaConsultaUtc);

        var resultado = await _coleccionEscritura.UpdateOneAsync(
            Builders<RequisicionInsumos>.Filter.Eq(r => r.Id, id), actualizacion, cancellationToken: cancellationToken);
        return resultado.MatchedCount > 0;
    }

    public async Task<bool> AgregarRecepcionAsync(
        Guid id,
        RecepcionInsumos recepcion,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(recepcion);

        // Solo si ese folio de salida no se había recibido: evita dos recepciones de la misma salida.
        var filtro = Builders<RequisicionInsumos>.Filter.And(
            Builders<RequisicionInsumos>.Filter.Eq(r => r.Id, id),
            Builders<RequisicionInsumos>.Filter.Not(
                Builders<RequisicionInsumos>.Filter.ElemMatch(r => r.Recepciones, x => x.FolioSalida == recepcion.FolioSalida)));

        var actualizacion = Builders<RequisicionInsumos>.Update.Push(r => r.Recepciones, recepcion);

        var resultado = await _coleccionEscritura.UpdateOneAsync(filtro, actualizacion, cancellationToken: cancellationToken);
        return resultado.MatchedCount > 0;
    }

    public async Task<bool> MarcarAcuseRecepcionAsync(
        Guid id,
        string folioSalida,
        string estadoAlmacen,
        CancellationToken cancellationToken = default)
    {
        var filtro = Builders<RequisicionInsumos>.Filter.And(
            Builders<RequisicionInsumos>.Filter.Eq(r => r.Id, id),
            Builders<RequisicionInsumos>.Filter.ElemMatch(r => r.Recepciones, x => x.FolioSalida == folioSalida));

        // FirstMatchingElement() es el operador posicional "$": solo cambia la recepción que hizo match.
        var actualizacion = Builders<RequisicionInsumos>.Update
            .Set(r => r.Recepciones.FirstMatchingElement().AcuseEnviado, true)
            .Set(r => r.EstadoAlmacen, estadoAlmacen);

        var resultado = await _coleccionEscritura.UpdateOneAsync(filtro, actualizacion, cancellationToken: cancellationToken);
        return resultado.MatchedCount > 0;
    }

    private async Task AsegurarIndicesUnaVezAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.CompareExchange(ref _indicesInicializados, 1, 0) != 0)
        {
            return;
        }

        try
        {
            var indiceFolioAlmacen = new CreateIndexModel<RequisicionInsumos>(
                Builders<RequisicionInsumos>.IndexKeys.Ascending(r => r.FolioAlmacen),
                new CreateIndexOptions { Name = "ix_folio_almacen" });

            var indiceFolioIngreso = new CreateIndexModel<RequisicionInsumos>(
                Builders<RequisicionInsumos>.IndexKeys.Ascending(r => r.FolioIngreso),
                new CreateIndexOptions { Name = "ix_folio_ingreso" });

            await _coleccionEscritura.Indexes.CreateManyAsync(
                [indiceFolioAlmacen, indiceFolioIngreso],
                cancellationToken);
        }
        catch
        {
            Interlocked.Exchange(ref _indicesInicializados, 0);
            throw;
        }
    }
}
