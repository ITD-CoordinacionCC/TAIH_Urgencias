using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos;
using Urgencias.Domain.Constantes;

namespace Urgencias.Application.CasosUso.Insumos.ConsultarAlertasInsumos;

/// <summary>Alertas pendientes de insumos críticos que manda Almacén al tablero de Urgencias.</summary>
[AutorizarRoles(RolesUrgencias.Enfermeria, RolesUrgencias.Medico)]
public sealed record ConsultarAlertasInsumosQuery()
    : IQuery<Resultado<IReadOnlyList<AlertaInsumoDto>>>;
