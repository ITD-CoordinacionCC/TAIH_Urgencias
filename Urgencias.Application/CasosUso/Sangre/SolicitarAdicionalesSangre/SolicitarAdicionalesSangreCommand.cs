using Urgencias.Application.CasosUso.Sangre.SolicitarSangreEstabilizacion;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;

namespace Urgencias.Application.CasosUso.Sangre.SolicitarAdicionalesSangre;

/// <summary>
/// CU15: pedir más unidades del mismo componente sobre un folio de Banco ya creado.
/// Cada petición lleva su propio UID. Si Banco no responde, se reintenta mandando el mismo
/// UidAdicional que devolvió el error, así Banco no la cuenta dos veces.
/// </summary>
[AutorizarRoles(RolesUrgencias.Medico)]
public sealed record SolicitarAdicionalesSangreCommand(
    string Folio,
    string FolioBancoSangre,
    int Cantidad,
    Guid? UidAdicional = null)
    : ICommand<Resultado<SolicitudSangreResponse>>;
