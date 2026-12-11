using Urgencias.Domain.Entidades;

namespace Urgencias.Application.Repositorios;

/// <summary>
/// Requisiciones de insumos a Almacén (CU21), colección "requisiciones_insumos".
/// Las lecturas de este repositorio son para validar dentro de comandos: van al Primario.
/// Todas las escrituras son parciales ($set/$push), sin reemplazar el documento.
/// </summary>
public interface IRequisicionInsumosRepositorio
{
    /// <summary>Guarda la requisición ANTES de mandarla a Almacén (estado PENDIENTE_ENVIO).</summary>
    Task AgregarAsync(RequisicionInsumos requisicion, CancellationToken cancellationToken = default);

    /// <summary>Busca por borradorId (para reintentos sin duplicar).</summary>
    Task<RequisicionInsumos?> ObtenerPorIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<RequisicionInsumos?> ObtenerPorFolioAlmacenAsync(string folioAlmacen, CancellationToken cancellationToken = default);

    /// <summary>CU23: requisiciones ligadas a un folio de ingreso.</summary>
    Task<IReadOnlyList<RequisicionInsumos>> ListarPorFolioIngresoAsync(string folioIngreso, CancellationToken cancellationToken = default);

    /// <summary>Resultado del envío: folio (si Almacén lo dio) y estado.</summary>
    Task<bool> RegistrarResultadoEnvioAsync(
        Guid id,
        string? folioAlmacen,
        string estadoAlmacen,
        CancellationToken cancellationToken = default);

    /// <summary>Guarda lo que informó Almacén en el seguimiento: estado, cantidades por partida y folios de salida.</summary>
    Task<bool> ActualizarSeguimientoAsync(
        Guid id,
        string estadoAlmacen,
        IReadOnlyList<PartidaRequisicion> partidas,
        IReadOnlyList<string> comprobantes,
        DateTimeOffset fechaConsultaUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Agrega la recepción de un folio de salida solo si ese folio no se había recibido.
    /// Devuelve false si ya existía (dos personas no registran la misma salida).
    /// </summary>
    Task<bool> AgregarRecepcionAsync(
        Guid id,
        RecepcionInsumos recepcion,
        CancellationToken cancellationToken = default);

    /// <summary>Almacén confirmó el acuse de esa salida: se marca y se guarda el nuevo estado.</summary>
    Task<bool> MarcarAcuseRecepcionAsync(
        Guid id,
        string folioSalida,
        string estadoAlmacen,
        CancellationToken cancellationToken = default);
}
