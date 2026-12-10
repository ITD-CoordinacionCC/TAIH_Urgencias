using Urgencias.Application.CasosUso.Sangre.SolicitarSangreEstabilizacion;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;

namespace Urgencias.Application.CasosUso.Sangre.ActualizarSolicitudSangre;

/// <summary>
/// CU15/CU23: pregunta a Banco (GET /api/v1/solicitudes/{folio}) cómo va la solicitud y guarda
/// el estado y las unidades entregadas. Es un comando porque escribe en el ingreso:
/// así CU24 manda a Quirófano solicitadas, entregadas y pendientes al día.
/// </summary>
[AutorizarRoles(RolesUrgencias.Medico, RolesUrgencias.Enfermeria)]
public sealed record ActualizarSolicitudSangreCommand(
    string Folio,
    string FolioBancoSangre)
    : ICommand<Resultado<SolicitudSangreResponse>>;
