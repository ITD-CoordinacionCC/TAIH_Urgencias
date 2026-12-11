using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Medicamentos.RegistrarAdministracionMedicamento;

/// <summary>
/// CU20: Registrar administración de medicamento (Enfermería): medicamento, dosis, vía y hora.
/// Es interno de Urgencias. No exige valoración iniciada: a un paciente en rojo se le administran
/// medicamentos durante la estabilización.
/// </summary>
[AutorizarRoles(RolesUrgencias.Enfermeria)]
public sealed record RegistrarAdministracionMedicamentoCommand(
    string Folio,
    string Medicamento,
    decimal Dosis,
    UnidadDosis Unidad,
    ViaAdministracion Via,
    DateTimeOffset HoraAdministracion,
    string? ClaveCuadroBasico = null,
    string? Observaciones = null)
    : ICommand<Resultado<RegistrarAdministracionMedicamentoResponse>>;

public sealed record RegistrarAdministracionMedicamentoResponse(
    Guid AdministracionId,
    string Folio,
    string Medicamento,
    decimal Dosis,
    UnidadDosis Unidad,
    ViaAdministracion Via,
    DateTimeOffset HoraAdministracionUtc,
    DateTimeOffset FechaRegistroUtc);
