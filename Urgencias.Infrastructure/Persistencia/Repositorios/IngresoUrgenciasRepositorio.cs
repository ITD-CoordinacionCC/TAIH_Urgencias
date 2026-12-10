using MongoDB.Driver;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Infrastructure.Persistencia.Repositorios;

/// <summary>
/// Implementación MongoDB del repositorio de ingresos de Urgencias.
/// Usa filtros fuertemente tipados (Builders&lt;T&gt;.Filter) contra inyección NoSQL.
/// </summary>
public sealed class IngresoUrgenciasRepositorio : IIngresoUrgenciasRepositorio
{
    private const string NombreColeccion = "ingresos_urgencias";

    private readonly IMongoCollection<IngresoUrgencias> _coleccionEscritura;
    private readonly IMongoCollection<IngresoUrgencias> _coleccionLectura;
    private static int _indicesInicializados;

    public IngresoUrgenciasRepositorio(UrgenciasMongoContext context)
    {
        _coleccionEscritura = context.ObtenerColeccionEscritura<IngresoUrgencias>(NombreColeccion);
        _coleccionLectura = context.ObtenerColeccionLectura<IngresoUrgencias>(NombreColeccion);
    }

    public async Task GuardarAsync(IngresoUrgencias ingreso, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ingreso);
        await AsegurarIndicesUnaVezAsync(cancellationToken);
        await _coleccionEscritura.InsertOneAsync(ingreso, cancellationToken: cancellationToken);
    }

    public async Task ActualizarAsync(IngresoUrgencias ingreso, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ingreso);
        var filtro = Builders<IngresoUrgencias>.Filter.Eq(i => i.Id, ingreso.Id);
        await _coleccionEscritura.ReplaceOneAsync(filtro, ingreso, cancellationToken: cancellationToken);
    }

    public async Task<bool> ExisteIngresoActivoPorPacienteAsync(
        Guid pacienteUuid,
        CancellationToken cancellationToken = default)
    {
        var filtro = Builders<IngresoUrgencias>.Filter.And(
            Builders<IngresoUrgencias>.Filter.Eq(i => i.PacienteUuid, pacienteUuid),
            Builders<IngresoUrgencias>.Filter.Ne(i => i.Estado, EstadoIngresoUrgencias.Egresado));

        var count = await _coleccionEscritura.CountDocumentsAsync(
            filtro,
            new CountOptions { Limit = 1 },
            cancellationToken);

        return count > 0;
    }

    public async Task<IngresoUrgencias?> ObtenerPorFolioAsync(
        string folio,
        CancellationToken cancellationToken = default)
    {
        var filtro = Builders<IngresoUrgencias>.Filter.Eq(i => i.Folio, folio);
        return await _coleccionEscritura.Find(filtro).FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IngresoUrgencias?> ObtenerPorFolioLecturaAsync(
        string folio,
        CancellationToken cancellationToken = default)
    {
        var filtro = Builders<IngresoUrgencias>.Filter.Eq(i => i.Folio, folio);
        return await _coleccionLectura.Find(filtro).FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<IngresoUrgencias>> ListarActivosAsync(
        EstadoIngresoUrgencias? estado = null,
        CancellationToken cancellationToken = default)
    {
        var filtro = estado.HasValue
            ? Builders<IngresoUrgencias>.Filter.Eq(i => i.Estado, estado.Value)
            : Builders<IngresoUrgencias>.Filter.Ne(i => i.Estado, EstadoIngresoUrgencias.Egresado);

        return await _coleccionLectura
            .Find(filtro)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<string, int>> ContarActivosPorConsultorioAsync(
        CancellationToken cancellationToken = default)
    {
        var filtro = Builders<IngresoUrgencias>.Filter.And(
            Builders<IngresoUrgencias>.Filter.Ne(i => i.Estado, EstadoIngresoUrgencias.Egresado),
            Builders<IngresoUrgencias>.Filter.Ne(i => i.ConsultorioAsignadoId, null));

        var activosConConsultorio = await _coleccionLectura
            .Find(filtro)
            .Project(i => i.ConsultorioAsignadoId)
            .ToListAsync(cancellationToken);

        return activosConConsultorio
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .GroupBy(id => id!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
    }

    private async Task AsegurarIndicesUnaVezAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.CompareExchange(ref _indicesInicializados, 1, 0) != 0)
        {
            return;
        }

        try
        {
            var indiceFolioUnico = new CreateIndexModel<IngresoUrgencias>(
                Builders<IngresoUrgencias>.IndexKeys.Ascending(i => i.Folio),
                new CreateIndexOptions { Name = "ux_folio", Unique = true });

            var indicePacienteActivo = new CreateIndexModel<IngresoUrgencias>(
                Builders<IngresoUrgencias>.IndexKeys
                    .Ascending(i => i.PacienteUuid)
                    .Ascending(i => i.Estado),
                new CreateIndexOptions { Name = "ix_paciente_estado" });

            var indiceTablero = new CreateIndexModel<IngresoUrgencias>(
                Builders<IngresoUrgencias>.IndexKeys
                    .Ascending(i => i.Estado)
                    .Ascending(i => i.PrioridadActual)
                    .Ascending(i => i.HoraLlegadaUtc),
                new CreateIndexOptions { Name = "ix_tablero_espera" });

            await _coleccionEscritura.Indexes.CreateManyAsync(
                [indiceFolioUnico, indicePacienteActivo, indiceTablero],
                cancellationToken);
        }
        catch
        {
            Interlocked.Exchange(ref _indicesInicializados, 0);
            throw;
        }
    }
}
