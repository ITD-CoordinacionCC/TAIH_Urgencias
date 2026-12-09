namespace Urgencias.Application.ModulosExternos.Contratos;

/// <summary>
/// Lo que Urgencias necesita mandar a Almacén (CU21).
/// Suposición: los campos son nuestra propuesta; se ajustan cuando Almacén publique su API.
/// </summary>
public sealed record SolicitudInsumos(
    string FolioSolicitud,
    string FolioIngreso,
    string ClaveInsumo,
    int Cantidad,
    string SolicitadoPor);
