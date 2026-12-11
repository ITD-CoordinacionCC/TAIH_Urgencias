using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Insumos.SolicitarInsumos;

/// <summary>
/// CU21: Solicitar insumos a Almacén (material de curación, suturas, catéteres...).
/// - Las claves salen de la lista fija de Almacén; FolioIngreso es opcional (si el insumo es para un paciente).
/// - Se guarda antes de enviar. Si Almacén no responde, queda pendiente: se reintenta mandando el mismo
///   BorradorId que devolvió la respuesta, así no se duplica.
/// </summary>
[AutorizarRoles(RolesUrgencias.Medico, RolesUrgencias.Enfermeria)]
public sealed record SolicitarInsumosCommand(
    PrioridadInsumos Prioridad,
    IReadOnlyList<PartidaSolicitudInsumo> Partidas,
    string? FolioIngreso = null,
    Guid? BorradorId = null)
    : ICommand<Resultado<RequisicionInsumosResponse>>;

public sealed record PartidaRequisicionResponse(
    string Clave,
    string Nombre,
    string Unidad,
    int Solicitada,
    int Aprobada,
    int Despachada,
    int Entregada,
    int Cancelada,
    int Pendiente);

/// <summary>Estado de una requisición tal como la guarda Urgencias.</summary>
public sealed record RequisicionInsumosResponse(
    Guid BorradorId,
    string? FolioAlmacen,
    string? FolioIngreso,
    string Prioridad,
    string Estado,
    bool PendienteEnvio,
    IReadOnlyList<PartidaRequisicionResponse> Partidas,
    IReadOnlyList<string> Comprobantes,
    IReadOnlyList<string> Avisos)
{
    public static RequisicionInsumosResponse Desde(
        RequisicionInsumos requisicion,
        bool pendienteEnvio,
        IReadOnlyList<string> avisos) =>
        new(requisicion.Id,
            requisicion.FolioAlmacen,
            requisicion.FolioIngreso,
            CodigosAlmacen.DePrioridad(requisicion.Prioridad),
            requisicion.EstadoAlmacen,
            pendienteEnvio,
            requisicion.Partidas
                .Select(p => new PartidaRequisicionResponse(
                    p.Clave, p.Nombre, p.Unidad, p.Solicitada, p.Aprobada, p.Despachada, p.Entregada, p.Cancelada, p.Pendiente))
                .ToList(),
            requisicion.Comprobantes.ToList(),
            avisos);
}
