using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Procedimientos.RegistrarConsentimientoInformado;

/// <summary>
/// CU16: Registrar consentimiento informado (Médico), solo para procedimientos de Quirófano.
/// Lo otorga el paciente, un familiar, su tutor o su representante legal (NOM-004 10.1.1).
/// Solo se registra en Urgencias: CU24 no lo exige y no viaja a Quirófano (Quirófano lo verifica con Trabajo Social).
/// </summary>
[AutorizarRoles(RolesUrgencias.Medico)]
public sealed record RegistrarConsentimientoInformadoCommand(
    string Folio,
    string ClaveProcedimiento,
    string ActoAutorizado,
    string RiesgosYBeneficios,
    bool AutorizaContingencias,
    OtorganteConsentimiento Otorgante,
    string NombreOtorgante,
    string Testigo1,
    string Testigo2,
    bool Aceptado,
    bool FirmadoEnPapel,
    string? Parentesco = null,
    string? MotivoNoFirmaPaciente = null)
    : ICommand<Resultado<RegistrarConsentimientoInformadoResponse>>;

public sealed record RegistrarConsentimientoInformadoResponse(
    Guid ConsentimientoId,
    string Folio,
    string ClaveProcedimiento,
    OtorganteConsentimiento Otorgante,
    bool Aceptado,
    DateTimeOffset FechaRegistroUtc,
    string? Aviso);
