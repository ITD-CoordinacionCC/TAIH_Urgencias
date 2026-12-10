using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Procedimientos.RegistrarProcedimiento;

/// <summary>
/// CU17: Registrar procedimiento (curación, sutura, canalización, sondaje, etc.).
/// Requiere la valoración médica iniciada (CU11).
/// </summary>
[AutorizarRoles(RolesUrgencias.Medico, RolesUrgencias.Enfermeria)]
public sealed record RegistrarProcedimientoCommand(
    string Folio,
    TipoProcedimiento Tipo,
    string? Descripcion = null,
    string? RegionAnatomica = null,
    string? Observaciones = null)
    : ICommand<Resultado<RegistrarProcedimientoResponse>>;

public sealed record RegistrarProcedimientoResponse(
    Guid ProcedimientoId,
    string Folio,
    TipoProcedimiento Tipo,
    string? Descripcion,
    DateTimeOffset FechaRegistroUtc);
