using Urgencias.Domain.Enums;

namespace Urgencias.Application.ModulosExternos.Contratos;

/// <summary>
/// Lo que Urgencias necesita mandar a Banco de Sangre (CU15).
/// Suposición: los campos son nuestra propuesta; se ajustan cuando Banco de Sangre publique su API.
/// </summary>
public sealed record SolicitudHemoderivados(
    string FolioSolicitud,
    string FolioIngreso,
    Guid PacienteUuid,
    ComponenteSanguineo Componente,
    int Unidades,
    GrupoSanguineo Grupo,
    FactorRh Rh,
    int NivelTriage,
    string SolicitadoPor);
