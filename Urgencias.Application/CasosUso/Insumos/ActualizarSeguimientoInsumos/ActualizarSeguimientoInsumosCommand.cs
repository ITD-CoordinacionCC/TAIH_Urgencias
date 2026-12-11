using Urgencias.Application.CasosUso.Insumos.SolicitarInsumos;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;

namespace Urgencias.Application.CasosUso.Insumos.ActualizarSeguimientoInsumos;

/// <summary>
/// CU21: pregunta a Almacén el seguimiento de una requisición (GET .../{folio}/seguimiento) y guarda el estado,
/// las cantidades por partida y los folios de salida. Es un comando porque escribe en la requisición.
/// </summary>
[AutorizarRoles(RolesUrgencias.Medico, RolesUrgencias.Enfermeria)]
public sealed record ActualizarSeguimientoInsumosCommand(string FolioAlmacen)
    : ICommand<Resultado<RequisicionInsumosResponse>>;
