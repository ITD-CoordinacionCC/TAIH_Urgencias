using Urgencias.Domain.Enums;

namespace Urgencias.Application.ModulosExternos.Contratos;

/// <summary>
/// Receta que Urgencias manda a Farmacia al prescribir (CU19).
/// [Suposición] Farmacia (equipo 5) no ha publicado su API: los campos son nuestra propuesta y se
/// ajustan cuando la publiquen. ClaveOrigen es el UID de la receta: reenviarla no la duplica.
/// </summary>
public sealed record SolicitudMedicamento(
    Guid ClaveOrigen,
    string FolioIngreso,
    Guid PacienteUuid,
    Guid? MedicoUuid,
    IReadOnlyList<PartidaSolicitudMedicamento> Partidas,
    string? Indicaciones);

public sealed record PartidaSolicitudMedicamento(
    string ClaveCuadroBasico,
    string Dosis,
    ViaAdministracion Via,
    string Frecuencia,
    int Cantidad);

/// <summary>
/// Respuesta de Farmacia a la receta. [Suposición] Estado: LISTA_PARA_RECOGER, PARCIAL_CON_VALE o RECHAZADA.
/// </summary>
public sealed record AcuseRecetaFarmacia(
    string FolioFarmacia,
    string Estado,
    IReadOnlyList<PartidaSurtidaFarmacia> Partidas,
    string? Mensaje);

public sealed record PartidaSurtidaFarmacia(
    string ClaveCuadroBasico,
    int Solicitada,
    int Surtida);
