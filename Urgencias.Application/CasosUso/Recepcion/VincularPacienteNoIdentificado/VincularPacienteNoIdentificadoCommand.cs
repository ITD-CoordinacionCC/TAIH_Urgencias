using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Recepcion.VincularPacienteNoIdentificado;

/// <summary>
/// CU05: Vincular paciente no identificado.
/// Une el folio provisional (CU04) con el UUID real en Expediente Clínico y lanza CU02
/// para validar derechohabiencia (y notificar a Trabajo Social si resulta rechazada).
/// </summary>
[AutorizarRoles(RolesUrgencias.Recepcionista)]
public sealed record VincularPacienteNoIdentificadoCommand(
    string FolioProvisional,
    Guid PacienteUuidReal,
    TipoDerechohabiente TipoDerechohabiente,
    string? ResponsableNombre = null,
    string? ResponsableTelefono = null,
    string? ResponsableParentesco = null)
    : ICommand<Resultado<VincularPacienteNoIdentificadoResponse>>;

public sealed record VincularPacienteNoIdentificadoResponse(
    string Folio,
    Guid PacienteUuidProvisional,
    Guid PacienteUuidReal,
    string NombrePaciente,
    int? EdadPacienteAnios,
    bool? EstaEmbarazada,
    EstadoDerechohabiencia EstadoDerechohabiencia,
    bool DerechohabienciaVigente,
    string? FolioNotificacionRechazo,
    DateTimeOffset FechaVinculacionUtc);
