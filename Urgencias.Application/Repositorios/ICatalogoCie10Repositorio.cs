using Urgencias.Domain.Entidades;

namespace Urgencias.Application.Repositorios;

/// <summary>
/// Catálogo CIE-10 de la Secretaría de Salud (colección "catalogo_cie10").
/// Lo carga Urgencias porque Expediente Clínico aún no ofrece uno. Si después lo ofrece,
/// basta con otra implementación de esta interfaz; los casos de uso no cambian.
/// </summary>
public interface ICatalogoCie10Repositorio
{
    /// <summary>Busca un código exacto ("I21.9" o "I219"). Devuelve null si no existe. Lee del Primario.</summary>
    Task<DiagnosticoCie10?> ObtenerPorCodigoAsync(
        string codigo,
        CancellationToken cancellationToken = default);

    /// <summary>Busca por inicio de código ("I21") o por texto de la descripción ("infarto"). Lee de los Secundarios.</summary>
    Task<IReadOnlyList<DiagnosticoCie10>> BuscarAsync(
        string texto,
        int limite,
        CancellationToken cancellationToken = default);
}