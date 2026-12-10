using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.Repositorios;

/// <summary>
/// Persistencia de la bandeja de referencias entrantes desde Consulta Externa (CU30).
/// Colección MongoDB: "referencias_externas".
/// </summary>
public interface IReferenciaExternaRepositorio
{
    /// <summary>
    /// Busca por clave de idempotencia (ModuloOrigen, FolioReferencia) en el nodo Primario.
    /// </summary>
    Task<ReferenciaExterna?> ObtenerPorOrigenYFolioAsync(
        string moduloOrigen,
        string folioReferencia,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Inserta la referencia en el Primario (resuelve duplicados concurrentes devolviendo la existente).
    /// </summary>
    Task<(ReferenciaExterna Referencia, bool CreadaNueva)> CrearSiNoExisteAsync(
        ReferenciaExterna referencia,
        CancellationToken cancellationToken = default);

    Task<ReferenciaExterna?> ObtenerPorFolioSolicitudAsync(
        string folioSolicitud,
        CancellationToken cancellationToken = default);

    Task<ReferenciaExterna?> ObtenerPorFolioSolicitudEscrituraAsync(
        string folioSolicitud,
        CancellationToken cancellationToken = default);

    Task ActualizarAsync(ReferenciaExterna referencia, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ReferenciaExterna>> ListarBandejaAsync(
        EstadoReferenciaExterna? estado = null,
        CancellationToken cancellationToken = default);
}
