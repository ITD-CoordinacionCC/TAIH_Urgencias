using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;

namespace Urgencias.Application.CasosUso.Valoracion.BuscarDiagnosticosCie10;

/// <summary>
/// Apoyo de CU13: busca en el catálogo CIE-10 por inicio de código ("I21") o por texto ("infarto"),
/// para que el médico elija el código en lugar de escribirlo de memoria.
/// </summary>
[AutorizarRoles(RolesUrgencias.Medico)]
public sealed record BuscarDiagnosticosCie10Query(string Texto)
    : IQuery<Resultado<IReadOnlyList<DiagnosticoCie10Dto>>>;

public sealed record DiagnosticoCie10Dto(string Codigo, string Descripcion);