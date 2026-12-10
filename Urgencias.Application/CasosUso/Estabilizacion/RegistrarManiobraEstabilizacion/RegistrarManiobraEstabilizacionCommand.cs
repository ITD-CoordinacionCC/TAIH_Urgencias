using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Estabilizacion.RegistrarManiobraEstabilizacion;

/// <summary>
/// CU14: Registrar maniobras de estabilización (RCP, vía aérea, control de hemorragia, etc.).
/// No exige valoración iniciada: un paciente en rojo se estabiliza antes de cualquier trámite.
/// </summary>
[AutorizarRoles(RolesUrgencias.Medico, RolesUrgencias.Enfermeria)]
public sealed record RegistrarManiobraEstabilizacionCommand(
    string Folio,
    TipoManiobraEstabilizacion Tipo,
    DateTimeOffset Inicio,
    ResultadoManiobra Resultado,
    DateTimeOffset? Fin = null,
    CodigoActivado CodigoActivado = CodigoActivado.Ninguno,
    string? Observaciones = null)
    : ICommand<Resultado<RegistrarManiobraEstabilizacionResponse>>;

public sealed record RegistrarManiobraEstabilizacionResponse(
    Guid ManiobraId,
    string Folio,
    TipoManiobraEstabilizacion Tipo,
    CodigoActivado CodigoActivado,
    ResultadoManiobra Resultado,
    DateTimeOffset InicioUtc,
    DateTimeOffset? FinUtc,
    DateTimeOffset FechaRegistroUtc);
