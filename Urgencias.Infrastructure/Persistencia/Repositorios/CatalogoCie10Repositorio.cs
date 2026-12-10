using System.Text;
using System.Text.RegularExpressions;
using MongoDB.Bson;
using MongoDB.Driver;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;

namespace Urgencias.Infrastructure.Persistencia.Repositorios;

/// <summary>
/// Catálogo CIE-10 en la colección "catalogo_cie10".
/// La primera vez que se usa, crea su índice de texto y carga el archivo
/// Persistencia/Datos/cie10.txt (incluido dentro del ensamblado). Si después se reemplaza
/// el archivo por uno más grande, los códigos nuevos se cargan solos en el siguiente arranque.
/// Sin contenedor "init": la carga la hace la propia API.
/// </summary>
public sealed class CatalogoCie10Repositorio : ICatalogoCie10Repositorio
{
    private const string NombreColeccion = "catalogo_cie10";
    private const string RecursoCatalogo = "Urgencias.Infrastructure.Persistencia.Datos.cie10.txt";
    private const char Separador = '|';

    private static int _catalogoInicializado;

    private readonly IMongoCollection<DiagnosticoCie10> _coleccionEscritura;
    private readonly IMongoCollection<DiagnosticoCie10> _coleccionLectura;

    public CatalogoCie10Repositorio(UrgenciasMongoContext context)
    {
        _coleccionEscritura = context.ObtenerColeccionEscritura<DiagnosticoCie10>(NombreColeccion);
        _coleccionLectura = context.ObtenerColeccionLectura<DiagnosticoCie10>(NombreColeccion);
    }

    public async Task<DiagnosticoCie10?> ObtenerPorCodigoAsync(
        string codigo,
        CancellationToken cancellationToken = default)
    {
        await AsegurarCatalogoUnaVezAsync(cancellationToken);

        var codigoNormalizado = DiagnosticoCie10.NormalizarCodigo(codigo);
        if (codigoNormalizado.Length == 0)
        {
            return null;
        }

        // Se usa dentro de un comando (CU13): se lee del Primario.
        var filtro = Builders<DiagnosticoCie10>.Filter.Eq(d => d.Id, codigoNormalizado);
        return await _coleccionEscritura.Find(filtro).FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<DiagnosticoCie10>> BuscarAsync(
        string texto,
        int limite,
        CancellationToken cancellationToken = default)
    {
        await AsegurarCatalogoUnaVezAsync(cancellationToken);

        var limpio = texto.Trim();
        FilterDefinition<DiagnosticoCie10> filtro;

        if (DiagnosticoCie10.PareceCodigo(limpio))
        {
            // Búsqueda por inicio de código. Regex.Escape evita que el texto se interprete como expresión.
            var prefijo = Regex.Escape(DiagnosticoCie10.NormalizarCodigo(limpio));
            filtro = Builders<DiagnosticoCie10>.Filter.Regex(d => d.Id, new BsonRegularExpression($"^{prefijo}"));
        }
        else
        {
            // Búsqueda por palabras en la descripción (índice de texto en español; ignora acentos).
            filtro = Builders<DiagnosticoCie10>.Filter.Text(limpio, new TextSearchOptions { Language = "spanish" });
        }

        return await _coleccionLectura
            .Find(filtro)
            .SortBy(d => d.Id)
            .Limit(limite)
            .ToListAsync(cancellationToken);
    }

    private async Task AsegurarCatalogoUnaVezAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.CompareExchange(ref _catalogoInicializado, 1, 0) != 0)
        {
            return;
        }

        try
        {
            var indiceTexto = new CreateIndexModel<DiagnosticoCie10>(
                Builders<DiagnosticoCie10>.IndexKeys.Text(d => d.Descripcion),
                new CreateIndexOptions { Name = "tx_descripcion", DefaultLanguage = "spanish" });

            await _coleccionEscritura.Indexes.CreateOneAsync(indiceTexto, cancellationToken: cancellationToken);

            var catalogo = LeerCatalogoIncluido();
            var existentes = await _coleccionEscritura.EstimatedDocumentCountAsync(cancellationToken: cancellationToken);

            if (catalogo.Count == 0 || existentes >= catalogo.Count)
            {
                return;
            }

            try
            {
                // Sin orden: si un código ya existe, se salta y sigue con los demás.
                await _coleccionEscritura.InsertManyAsync(
                    catalogo,
                    new InsertManyOptions { IsOrdered = false },
                    cancellationToken);
            }
            catch (MongoBulkWriteException<DiagnosticoCie10> ex)
                when (ex.WriteErrors.All(e => e.Category == ServerErrorCategory.DuplicateKey))
            {
                // Otra réplica de la API cargó los mismos códigos al mismo tiempo, o ya existían: no es error.
            }
        }
        catch
        {
            // Permite reintentar la carga si MongoDB no estaba listo al arranque.
            Interlocked.Exchange(ref _catalogoInicializado, 0);
            throw;
        }
    }

    private static List<DiagnosticoCie10> LeerCatalogoIncluido()
    {
        using var stream = typeof(CatalogoCie10Repositorio).Assembly.GetManifestResourceStream(RecursoCatalogo);
        if (stream is null)
        {
            return [];
        }

        using var lector = new StreamReader(stream, Encoding.UTF8);
        var catalogo = new Dictionary<string, DiagnosticoCie10>(StringComparer.Ordinal);

        while (lector.ReadLine() is { } linea)
        {
            if (string.IsNullOrWhiteSpace(linea) || linea.TrimStart().StartsWith('#'))
            {
                continue;
            }

            var partes = linea.Split(Separador, 2);
            if (partes.Length != 2 ||
                !DiagnosticoCie10.TieneFormatoCodigo(partes[0]) ||
                string.IsNullOrWhiteSpace(partes[1]))
            {
                continue;
            }

            var diagnostico = DiagnosticoCie10.Crear(partes[0], partes[1]);
            catalogo.TryAdd(diagnostico.Id, diagnostico);
        }

        return [.. catalogo.Values];
    }
}