namespace Urgencias.Application.ModulosExternos.Contratos;

/// <summary>
/// Consultorio de urgencias y médico asignado reportados por Trabajo Social (CU01).
/// [Suposición]: No conocemos el contrato real de Trabajo Social (equipo 4);
/// estos campos son una propuesta simulada y se ajustarán cuando publiquen su API.
/// </summary>
public sealed record ConsultorioDisponibleDto(
    string ConsultorioId,
    string Nombre,
    string Area,
    string MedicoId,
    string NombreMedico,
    bool Disponible,
    int CapacidadMaxima);
