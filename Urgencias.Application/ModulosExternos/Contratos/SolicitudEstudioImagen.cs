using Urgencias.Domain.Enums;

namespace Urgencias.Application.ModulosExternos.Contratos;

/// <summary>
/// Lo que Urgencias necesita mandar a Imagenología (CU22).
/// Suposición: los campos son nuestra propuesta; se ajustan cuando Imagenología publique su API.
/// </summary>
public sealed record SolicitudEstudioImagen(
    string FolioSolicitud,
    string FolioIngreso,
    Guid PacienteUuid,
    TipoEstudioImagen Tipo,
    string RegionAnatomica,
    string DiagnosticoPresuntivoCie10,
    int NivelTriage,
    string SolicitadoPor);
