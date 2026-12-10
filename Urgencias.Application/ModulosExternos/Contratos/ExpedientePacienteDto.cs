using Urgencias.Domain.Enums;

namespace Urgencias.Application.ModulosExternos.Contratos;

/// <summary>
/// Resumen clínico del paciente consultado en Expediente Clínico (equipo 9).
/// Lo consumen CU03 (recepción), CU11 (valoración), CU18 (validación de alergias)
/// y CU24 (Quirófano requiere UUID, edad y embarazo).
///
/// [Suposición]: No conocemos aún el contrato exacto de Expediente Clínico;
/// estos campos son nuestra propuesta y se ajustarán al recibir su especificación.
/// </summary>
public sealed record ExpedientePacienteDto(
    Guid PacienteUuid,
    string NombreCompleto,
    DateOnly? FechaNacimiento,
    int? EdadAnios,
    string? Sexo,
    bool? EstaEmbarazada,
    GrupoSanguineo? GrupoSanguineo,
    FactorRh? FactorRh,
    IReadOnlyList<string> Alergias,
    IReadOnlyList<string> AntecedentesCronicos,
    bool EsProvisional = false);

/// <summary>
/// Solicitud para crear un registro provisional en Expediente Clínico cuando llega un
/// paciente no identificado (CU04), de modo que cuente con un Guid válido para
/// Quirófano, Banco de Sangre y Farmacia.
/// [Suposición]: Pendiente confirmar con Expediente Clínico si ellos emiten este UUID
/// provisional o si Urgencias lo genera y luego lo fusiona en CU05.
/// </summary>
public sealed record SolicitudPacienteProvisional(
    string FolioProvisional,
    string DescripcionFisica,
    string? SexoAparente,
    int? EdadEstimadaAnios);
