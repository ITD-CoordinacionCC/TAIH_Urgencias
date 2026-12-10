using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Recepcion.RegistrarIngresoUrgencias;

/// <summary>
/// CU03: Registrar ingreso a urgencias.
/// Reglas de negocio confirmadas:
/// - Solo procede si CU02 fue Vigente.
/// - Busca al paciente por UUID en Expediente Clínico (obtiene nombre, edad y embarazo para CU24).
/// - Rechaza ingreso activo duplicado para el mismo paciente.
/// - Si no tiene responsable registrado, notifica a Trabajo Social (CU06).
/// </summary>
[AutorizarRoles(RolesUrgencias.Recepcionista)]
public sealed record RegistrarIngresoUrgenciasCommand(
    Guid PacienteUuid,
    string MotivoConsulta,
    FormaLlegada FormaLlegada,
    TipoDerechohabiente TipoDerechohabiente,
    string? ResponsableNombre = null,
    string? ResponsableTelefono = null,
    string? ResponsableParentesco = null)
    : ICommand<Resultado<RegistrarIngresoUrgenciasResponse>>;

public sealed record RegistrarIngresoUrgenciasResponse(
    Guid IngresoId,
    string Folio,
    Guid PacienteUuid,
    string NombrePaciente,
    int? EdadPacienteAnios,
    bool? EstaEmbarazada,
    EstadoIngresoUrgencias Estado,
    DateTimeOffset HoraLlegadaUtc,
    string? FolioNotificacionSinResponsable);
