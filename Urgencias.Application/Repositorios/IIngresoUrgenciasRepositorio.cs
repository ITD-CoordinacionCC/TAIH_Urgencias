using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.Repositorios;

/// <summary>
/// Persistencia de ingresos de Urgencias en MongoDB.
/// - Escrituras y validación de duplicados activos: nodo Primario.
/// - Consultas de lectura y tablero de espera: nodos Secundarios (SecondaryPreferred).
/// </summary>
public interface IIngresoUrgenciasRepositorio
{
    Task GuardarAsync(IngresoUrgencias ingreso, CancellationToken cancellationToken = default);

    Task ActualizarAsync(IngresoUrgencias ingreso, CancellationToken cancellationToken = default);

    /// <summary>
    /// Consulta en el nodo Primario si el paciente ya cuenta con un ingreso activo (no egresado).
    /// </summary>
    Task<bool> ExisteIngresoActivoPorPacienteAsync(
        Guid pacienteUuid,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Obtiene un ingreso por folio desde el nodo Primario (para comandos de escritura).
    /// </summary>
    Task<IngresoUrgencias?> ObtenerPorFolioAsync(
        string folio,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Obtiene un ingreso por folio desde nodos Secundarios (para consultas de lectura).
    /// </summary>
    Task<IngresoUrgencias?> ObtenerPorFolioLecturaAsync(
        string folio,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lista ingresos activos (no egresados) desde nodos Secundarios, filtrable por estado (CU10).
    /// </summary>
    Task<IReadOnlyList<IngresoUrgencias>> ListarActivosAsync(
        EstadoIngresoUrgencias? estado = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Cuenta cuántos ingresos activos están asignados a cada consultorio (para saturación en CU09).
    /// </summary>
    Task<IReadOnlyDictionary<string, int>> ContarActivosPorConsultorioAsync(
        CancellationToken cancellationToken = default);
}
