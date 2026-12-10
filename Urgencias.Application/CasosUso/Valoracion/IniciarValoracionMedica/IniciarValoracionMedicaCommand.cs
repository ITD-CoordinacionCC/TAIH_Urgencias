using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Valoracion.IniciarValoracionMedica;

/// <summary>
/// CU11: Iniciar valoración médica. El ingreso pasa a "En atención" y se consultan en
/// Expediente Clínico las alergias, enfermedades crónicas y tipo de sangre del paciente.
/// </summary>
[AutorizarRoles(RolesUrgencias.Medico)]
public sealed record IniciarValoracionMedicaCommand(string Folio)
    : ICommand<Resultado<IniciarValoracionMedicaResponse>>;

public sealed record IniciarValoracionMedicaResponse(
    string Folio,
    EstadoIngresoUrgencias Estado,
    string MedicoNombre,
    DateTimeOffset FechaInicioUtc,
    bool AntecedentesConsultados,
    IReadOnlyList<string> Alergias,
    IReadOnlyList<string> AntecedentesCronicos,
    GrupoSanguineo? GrupoSanguineo,
    FactorRh? FactorRh);