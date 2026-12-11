using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Egreso.EgresarPaciente;

/// <summary>
/// CU26: Egresar al paciente de urgencias (alta, traslado a piso o quirófano, referencia a otra unidad,
/// alta voluntaria o defunción). Cierra el folio y manda el reporte de atención a Expediente (CU29);
/// si es defunción, el reporte lleva los datos de EXP-8.
/// Reglas:
/// - Alta, traslados y referencia: requieren valoración iniciada y diagnóstico principal.
/// - Alta voluntaria y defunción: pueden ocurrir en cualquier momento del ingreso activo.
/// - Defunción: fecha y hora, y causa directa con código CIE-10 del catálogo.
/// - Si Expediente no responde, el egreso igual se guarda y el reporte queda PENDIENTE_ENVIO.
/// </summary>
[AutorizarRoles(RolesUrgencias.Medico)]
public sealed record EgresarPacienteCommand(
    string Folio,
    TipoEgreso Tipo,
    string? IndicacionesEgreso = null,
    string? UnidadDestino = null,
    string? FolioDestino = null,
    DateTimeOffset? FechaHoraDefuncion = null,
    string? CausaDefuncionCie10 = null,
    string? Observaciones = null)
    : ICommand<Resultado<EgresarPacienteResponse>>;

public sealed record EgresarPacienteResponse(
    string Folio,
    TipoEgreso Tipo,
    DateTimeOffset FechaEgresoUtc,
    string EstadoEnvioExpediente,
    string? FolioDocumentoExpediente,
    string? AvisoExpediente);
