using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Medicamentos.PrescribirMedicamento;

/// <summary>
/// CU19: Prescribir medicamento (Médico). Revisa alergias (CU18) antes de guardar y mandar la receta a Farmacia.
/// - Si hay coincidencia con una alergia, se bloquea salvo ConfirmarPeseAAlergia + JustificacionAlergia.
/// - Si Expediente no responde, se permite y la receta queda marcada como "alergias no verificadas".
/// - BorradorId: para reintentar el envío sin duplicar la receta (es el Id de la receta).
/// </summary>
[AutorizarRoles(RolesUrgencias.Medico)]
public sealed record PrescribirMedicamentoCommand(
    string Folio,
    IReadOnlyList<PartidaPrescripcion> Partidas,
    string? Indicaciones = null,
    bool ConfirmarPeseAAlergia = false,
    string? JustificacionAlergia = null,
    Guid? BorradorId = null)
    : ICommand<Resultado<PrescribirMedicamentoResponse>>;

public sealed record PartidaPrescripcion(
    string ClaveCuadroBasico,
    string Dosis,
    ViaAdministracion Via,
    string Frecuencia,
    int Cantidad);

public sealed record PartidaRecetaDto(
    string ClaveCuadroBasico,
    string Descripcion,
    string Dosis,
    ViaAdministracion Via,
    string Frecuencia,
    int Cantidad,
    int? Surtida);

public sealed record PrescribirMedicamentoResponse(
    Guid RecetaId,
    string Folio,
    string? FolioFarmacia,
    string EstadoFarmacia,
    bool PendienteEnvio,
    IReadOnlyList<PartidaRecetaDto> Partidas,
    bool AlergiasVerificadas,
    IReadOnlyList<string> AlergiasCoincidentes,
    IReadOnlyList<string> Avisos)
{
    public static PrescribirMedicamentoResponse Desde(
        string folio,
        RecetaUrgencias receta,
        bool pendienteEnvio,
        IReadOnlyList<string> avisos) =>
        new(
            receta.Id,
            folio,
            receta.FolioFarmacia,
            receta.EstadoFarmacia,
            pendienteEnvio,
            receta.Partidas
                .Select(p => new PartidaRecetaDto(
                    p.ClaveCuadroBasico,
                    p.Descripcion,
                    p.Dosis,
                    p.Via,
                    p.Frecuencia,
                    p.Cantidad,
                    receta.Surtido
                        .Find(s => string.Equals(s.ClaveCuadroBasico, p.ClaveCuadroBasico, StringComparison.OrdinalIgnoreCase))
                        ?.Surtida))
                .ToList(),
            receta.AlergiasVerificadas,
            receta.AlergiasCoincidentes,
            avisos);
}
