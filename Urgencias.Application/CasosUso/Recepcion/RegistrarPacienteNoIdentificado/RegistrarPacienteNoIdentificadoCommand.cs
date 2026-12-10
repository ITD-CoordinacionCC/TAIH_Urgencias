using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Recepcion.RegistrarPacienteNoIdentificado;

/// <summary>
/// CU04: Registrar paciente no identificado.
/// - Genera folio provisional (PROV-...).
/// - Resuelve un UUID provisional (Guid) mediante Expediente Clínico para que Quirófano,
///   Banco de Sangre y Farmacia puedan operar sin bloquearse.
/// - Dispara CU06 para avisar a Trabajo Social.
/// </summary>
[AutorizarRoles(RolesUrgencias.Recepcionista, RolesUrgencias.Enfermeria)]
public sealed record RegistrarPacienteNoIdentificadoCommand(
    string MotivoConsulta,
    string DescripcionFisica,
    FormaLlegada FormaLlegada,
    string? SexoAparente = null,
    int? EdadEstimadaAnios = null)
    : ICommand<Resultado<RegistrarPacienteNoIdentificadoResponse>>;

public sealed record RegistrarPacienteNoIdentificadoResponse(
    Guid IngresoId,
    string FolioProvisional,
    Guid PacienteUuidProvisional,
    EstadoIngresoUrgencias Estado,
    DateTimeOffset HoraLlegadaUtc,
    string? FolioNotificacionTrabajoSocial);
