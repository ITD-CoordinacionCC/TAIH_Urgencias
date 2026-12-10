using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Triage.AsignarPacienteAConsultorio;

/// <summary>
/// CU09: Asignar paciente a consultorio disponible según gravedad y saturación del consultorio.
/// [Suposición — pendiente #5]: Mientras el profesor confirma quién fija la capacidad de cada consultorio,
/// la saturación se calcula como (ingresos activos asignados / CapacidadMaxima reportada por Trabajo Social).
/// </summary>
[AutorizarRoles(RolesUrgencias.Enfermeria, RolesUrgencias.Medico, RolesUrgencias.Recepcionista)]
public sealed record AsignarPacienteAConsultorioCommand(
    string Folio,
    string? ConsultorioIdPreferido = null)
    : ICommand<Resultado<AsignarPacienteAConsultorioResponse>>;

public sealed record AsignarPacienteAConsultorioResponse(
    string Folio,
    PrioridadTriage Prioridad,
    string ConsultorioId,
    string ConsultorioNombre,
    string Area,
    string MedicoId,
    string NombreMedico,
    int PacientesActivosEnConsultorio,
    int CapacidadMaxima,
    double PorcentajeSaturacion);
