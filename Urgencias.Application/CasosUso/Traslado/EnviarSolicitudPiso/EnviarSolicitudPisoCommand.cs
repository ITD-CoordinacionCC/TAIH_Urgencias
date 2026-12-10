using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Traslado.EnviarSolicitudPiso;

/// <summary>
/// CU25: Enviar al paciente a Piso Hospitalario (hospitalización o terapia intensiva).
/// - Los diagnósticos se toman del ingreso (CU13), no se vuelven a capturar.
/// - El UUID del médico sale del claim "personalUuid"; edad y embarazo del ingreso (null si no se saben).
/// - Lo que pase después es asunto de Piso; Urgencias solo consulta el estado.
/// </summary>
[AutorizarRoles(RolesUrgencias.Medico)]
public sealed record EnviarSolicitudPisoCommand(
    string Folio,
    ServicioDestinoPiso ServicioDestino,
    bool EsUrgente,
    string Motivo)
    : ICommand<Resultado<EnviarSolicitudPisoResponse>>;

/// <summary>Si Piso no respondió, Pendiente = true: se reenviará con la misma ClaveOrigen sin duplicarse.</summary>
public sealed record EnviarSolicitudPisoResponse(
    string Folio,
    Guid ClaveOrigen,
    string? FolioSolicitudPiso,
    string Estado,
    bool Pendiente);
