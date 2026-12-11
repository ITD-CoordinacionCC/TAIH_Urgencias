using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Constantes;

namespace Urgencias.Application.CasosUso.Insumos.ConfirmarRecepcionInsumos;

/// <summary>
/// CU21: confirmar la recepción de una salida de Almacén (por folio de salida): quién recibió,
/// cuánto se aceptó de cada insumo y observaciones o diferencias.
/// La recepción se guarda en Urgencias aunque Almacén no responda; el acuse se reintenta con el mismo folio de salida.
/// La ruta del acuse en Almacén está pendiente: hoy solo funciona con el simulador.
/// </summary>
[AutorizarRoles(RolesUrgencias.Medico, RolesUrgencias.Enfermeria)]
public sealed record ConfirmarRecepcionInsumosCommand(
    string FolioAlmacen,
    string FolioSalida,
    IReadOnlyList<PartidaAceptadaInsumo> Partidas,
    string? Observaciones = null)
    : ICommand<Resultado<RecepcionInsumosResponse>>;

/// <summary>AcusePendiente = true si la recepción quedó guardada pero Almacén no confirmó el acuse.</summary>
public sealed record RecepcionInsumosResponse(
    string FolioAlmacen,
    string FolioSalida,
    string Estado,
    bool AcusePendiente);
