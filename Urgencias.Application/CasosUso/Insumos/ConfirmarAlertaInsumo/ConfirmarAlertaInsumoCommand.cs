using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;

namespace Urgencias.Application.CasosUso.Insumos.ConfirmarAlertaInsumo;

/// <summary>
/// Confirmar (acusar) una alerta de insumo de Almacén. Lo hace enfermería, a su nombre:
/// se manda su JWT y su personalUuid, como pide Almacén.
/// </summary>
[AutorizarRoles(RolesUrgencias.Enfermeria)]
public sealed record ConfirmarAlertaInsumoCommand(string AlertaId)
    : ICommand<Resultado<ConfirmarAlertaInsumoResponse>>;

public sealed record ConfirmarAlertaInsumoResponse(string AlertaId, Guid PersonalUuid, DateTimeOffset FechaAcuseUtc);
