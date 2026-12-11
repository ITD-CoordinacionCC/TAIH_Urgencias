using Urgencias.Domain.Enums;

namespace Urgencias.Application.ModulosExternos.Contratos;

/// <summary>Una partida de la solicitud: clave del catálogo de Almacén y cantidad.</summary>
public sealed record PartidaSolicitudInsumo(string Clave, int Cantidad);

/// <summary>
/// POST /api/solicitudes-insumos de Almacén (CU21). BorradorId es nuestro UID: se reutiliza al reintentar
/// (Almacén responde 200 con el mismo folio). El areaSolicitanteId y el moduloOrigen los pone el cliente
/// desde la configuración (Urgencias__AreaSolicitanteId).
/// </summary>
public sealed record SolicitudInsumosAlmacen(
    Guid BorradorId,
    PrioridadInsumos Prioridad,
    IReadOnlyList<PartidaSolicitudInsumo> Partidas);

/// <summary>Respuesta del POST: folio de la requisición y su estado.</summary>
public sealed record AcuseSolicitudInsumos(string Folio, string Estado);

/// <summary>
/// Cantidades de una partida en el seguimiento.
/// Suposición: los nombres exactos de los campos de Almacén están pendientes; el cliente HTTP los mapeará.
/// </summary>
public sealed record SeguimientoPartidaDto(
    string Clave,
    int Solicitada,
    int Aprobada,
    int Despachada,
    int Entregada,
    int Cancelada,
    int Pendiente);

/// <summary>
/// GET /api/solicitudes-insumos/{folio}/seguimiento. Estados: SOLICITADA, AUTORIZADA, EN_SURTIDO, SURTIDA,
/// SURTIDA_PARCIAL, RECIBIDA, RECHAZADA o CANCELADA. Partidas en null si Almacén no informa cantidades.
/// Comprobantes son los folios de salida.
/// </summary>
public sealed record SeguimientoInsumosDto(
    string Folio,
    string Estado,
    IReadOnlyList<SeguimientoPartidaDto>? Partidas,
    IReadOnlyList<string> Comprobantes,
    DateTime? FechaActualizacion);

/// <summary>Cantidad aceptada de un insumo al recibir una salida.</summary>
public sealed record PartidaAceptadaInsumo(string Clave, int CantidadAceptada);

/// <summary>
/// Acuse de recepción por folio de salida: quién recibió, cuánto se aceptó y observaciones o diferencias.
/// La ruta de Almacén está pendiente: por ahora solo existe en el simulador.
/// </summary>
public sealed record AcuseRecepcionInsumos(
    string FolioSalida,
    string RecibidoPor,
    string Rol,
    Guid? PersonalUuid,
    IReadOnlyList<PartidaAceptadaInsumo> PartidasAceptadas,
    string? Observaciones);

/// <summary>Insumo de la lista fija que manda Almacén (Enfermería elige de esta lista).</summary>
public sealed record InsumoCatalogoDto(string Clave, string Nombre, string Unidad);
