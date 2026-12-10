using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Traslado.EnviarSolicitudCirugia;

/// <summary>
/// CU24: Enviar solicitud de cirugía a Quirófano (contrato URG-QX acordado).
/// - Edad y embarazo salen del ingreso (null si no se conocen; Quirófano lo acepta).
/// - El UUID del médico sale del claim "personalUuid" del token.
/// - La sangre indicada aquí es la de la CIRUGÍA: la pide Quirófano a Banco de Sangre. La de estabilización es CU15.
/// [Suposición]: Diagnóstico y CIE-10 se capturan aquí mientras CU13 (Persona B) no los guarde en el ingreso.
/// [Pendiente]: El consentimiento no viaja en la solicitud; Quirófano lo verifica con Trabajo Social.
/// </summary>
[AutorizarRoles(RolesUrgencias.Medico)]
public sealed record EnviarSolicitudCirugiaCommand(
    string Folio,
    string ClaveProcedimiento,
    string Diagnostico,
    string Cie10,
    TipoCirugia TipoCirugia,
    bool RequiereSangre,
    string? ComponenteSangre,
    int? UnidadesSangre)
    : ICommand<Resultado<EnviarSolicitudCirugiaResponse>>;

/// <summary>
/// Si Quirófano no respondió, Pendiente = true y la solicitud queda guardada para reintentarse
/// con la misma ClaveOrigen (no se duplica). El caso de uso no falla.
/// </summary>
public sealed record EnviarSolicitudCirugiaResponse(
    string Folio,
    Guid ClaveOrigen,
    string? FolioSolicitudQuirofano,
    string Estado,
    bool Pendiente,
    IReadOnlyList<string> Avisos);
