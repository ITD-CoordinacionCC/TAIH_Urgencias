using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.ModulosExternos;

/// <summary>
/// Banco de Sangre v0.3.0 (CU15). Solo sangre de ESTABILIZACIÓN: la de la cirugía la pide Quirófano.
/// Si Banco rechaza los datos lanza HttpRequestException con el código 4xx.
/// Si no responde (red, timeout o 5xx) lanza HttpRequestException, TimeoutException o TaskCanceledException.
/// </summary>
public interface IBancoDeSangreCliente : IModuloExterno
{
    Task<AcuseSolicitudSangre> CrearSolicitudAsync(
        SolicitudSangre solicitud,
        CancellationToken cancellationToken = default);

    Task<AcuseSolicitudSangre> SolicitarAdicionalesAsync(
        string folioBancoSangre,
        AdicionalSangre adicional,
        CancellationToken cancellationToken = default);

    /// <summary>Devuelve null si Banco no conoce el folio (404).</summary>
    Task<EstadoSolicitudSangreDto?> ConsultarSolicitudAsync(
        string folioBancoSangre,
        CancellationToken cancellationToken = default);

    /// <summary>GET /api/v1/disponibilidad. Banco responde 503 cuando no hay: eso es false.</summary>
    Task<bool> ConsultarDisponibilidadAsync(
        ComponenteSanguineo componente,
        GrupoSanguineo? grupo,
        FactorRh? factorRh,
        CancellationToken cancellationToken = default);
}
