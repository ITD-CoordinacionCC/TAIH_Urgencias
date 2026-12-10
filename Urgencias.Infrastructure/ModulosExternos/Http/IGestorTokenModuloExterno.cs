using Urgencias.Domain.Enums;

namespace Urgencias.Infrastructure.ModulosExternos.Http;

/// <summary>
/// Administra la obtención, caché en memoria y renovación automática de tokens Bearer
/// para llamar a cada módulo externo con client_id y client_secret.
/// </summary>
public interface IGestorTokenModuloExterno
{
    /// <summary>
    /// Obtiene un token válido para el módulo indicado. Devuelve null si el módulo
    /// no tiene TokenUrl configurada (entornos sin auth saliente).
    /// </summary>
    Task<string?> ObtenerTokenAsync(DepartamentoExterno modulo, CancellationToken cancellationToken = default);

    /// <summary>
    /// Invalida el token en caché de un módulo (por ejemplo, si el destino respondió HTTP 401).
    /// </summary>
    void InvalidarToken(DepartamentoExterno modulo);
}
