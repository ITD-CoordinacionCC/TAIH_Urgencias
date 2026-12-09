using Urgencias.Domain.Enums;

namespace Urgencias.Application.ModulosExternos.Contratos;

/// <summary>
/// Lo que Urgencias necesita mandar a Farmacia al prescribir (CU19).
/// Suposición: los campos son nuestra propuesta; se ajustan cuando Farmacia publique su API.
/// </summary>
public sealed record SolicitudMedicamento(
    string FolioSolicitud,
    string FolioIngreso,
    Guid PacienteUuid,
    string ClaveCuadroBasico,
    string Dosis,
    ViaAdministracion Via,
    string Frecuencia,
    int Cantidad,
    string PrescritoPor);
