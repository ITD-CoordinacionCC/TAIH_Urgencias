using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.Repositorios;

/// <summary>
/// Repositorio de la colección común "solicitudes_externas".
/// Garantiza guardar ANTES de enviar y reutilizar el mismo UidOrigen en reintentos.
/// </summary>
public interface ISolicitudExternaRepositorio
{
    /// <summary>
    /// Crea el registro en el nodo Primario antes de realizar la llamada saliente.
    /// Si ya existe un registro con el mismo (Modulo, UidOrigen), devuelve el existente sin duplicar.
    /// </summary>
    Task<SolicitudExternaRegistro> ObtenerOCrearAntesDeEnviarAsync(
        SolicitudExternaRegistro registro,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Registra el resultado de un intento de envío en el nodo Primario (incrementa Intentos).
    /// </summary>
    Task RegistrarResultadoEnvioAsync(
        Guid id,
        string? folioExterno,
        EstadoSolicitudExternaRegistro nuevoEstado,
        string? estadoExternoOriginal,
        string? ultimoError,
        DateTimeOffset fechaIntentoUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Actualiza el estado y la marca de última consulta tras consultar al módulo externo (CU23).
    /// </summary>
    Task ActualizarConsultaEstadoAsync(
        Guid id,
        EstadoSolicitudExternaRegistro nuevoEstado,
        string? estadoExternoOriginal,
        DateTimeOffset fechaConsultaUtc,
        CancellationToken cancellationToken = default);

    Task<SolicitudExternaRegistro?> ObtenerPorUidOrigenAsync(
        DepartamentoExterno modulo,
        Guid uidOrigen,
        CancellationToken cancellationToken = default);

    Task<SolicitudExternaRegistro?> ObtenerPorFolioExternoAsync(
        DepartamentoExterno modulo,
        string folioExterno,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SolicitudExternaRegistro>> ListarPorFolioIngresoAsync(
        string folioIngreso,
        CancellationToken cancellationToken = default);
}
