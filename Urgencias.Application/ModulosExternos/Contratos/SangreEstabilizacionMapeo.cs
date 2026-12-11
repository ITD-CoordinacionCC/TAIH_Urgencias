using Urgencias.Domain.Comun;
using Urgencias.Domain.Entidades;

namespace Urgencias.Application.ModulosExternos.Contratos;

/// <summary>
/// Convierte la sangre de estabilización que se pidió a Banco (CU15) al campo "sangreEstabilizacion"
/// que viaja a Quirófano (CU24) y a Piso (CU25), para que no la vuelvan a pedir.
/// - Solo va lo que ya tiene folio de Banco (lo PENDIENTE_ENVIO aún no existe para Banco).
/// - Una solicitud rechazada o cancelada sin unidades entregadas no aporta nada y no se manda.
/// </summary>
public static class SangreEstabilizacionMapeo
{
    public static IReadOnlyList<SangreEstabilizacion> DesdeIngreso(IEnumerable<SolicitudSangreEstabilizacion> solicitudes) =>
        solicitudes
            .Where(s => !string.IsNullOrWhiteSpace(s.FolioBancoSangre))
            .Where(s => s.Entregadas > 0 || s.Pendientes > 0)
            .OrderBy(s => s.FechaSolicitudUtc)
            .Select(s => new SangreEstabilizacion(
                s.FolioBancoSangre!,
                CodigosBancoSangre.DeComponente(s.Componente),
                s.Solicitadas,
                s.Entregadas,
                s.Pendientes))
            .ToList();
}
