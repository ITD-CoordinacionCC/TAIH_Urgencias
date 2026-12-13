using MediatR;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Medicamentos.PrescribirMedicamento;
using Urgencias.Application.CasosUso.Medicamentos.ValidarAlergias;
using Urgencias.Domain.Enums;
using Urgencias.Web.Front;

namespace Urgencias.Web.Pages.Valoracion;

/// <summary>
/// Pantalla de B en el front (solo médico): CU18 revisar alergias y CU19 prescribir a Farmacia.
/// - ALERGIA_DETECTADA: pide confirmar y justificar, y reenvía con ConfirmarPeseAAlergia = true.
/// - Farmacia no respondió (PendienteEnvio): botón Reintentar con BorradorId = RecetaId (no se duplica).
/// Los textos de alergias vienen de Expediente: Razor los codifica (sin Html.Raw).
/// </summary>
public sealed class MedicamentosModel : PaginaUrgenciasModel
{
    public const int PartidasEnPantalla = 3;

    /// <summary>Cuadro básico de Farmacia simulada (no hay consulta de catálogo todavía).</summary>
    public static readonly IReadOnlyList<(string Clave, string Nombre)> CuadroBasico =
    [
        ("SIM-MED-001", "Paracetamol 500 mg, tableta"),
        ("SIM-MED-002", "Ketorolaco 30 mg/ml, solución inyectable"),
        ("SIM-MED-003", "Ceftriaxona 1 g, solución inyectable"),
        ("SIM-MED-004", "Omeprazol 40 mg, solución inyectable"),
        ("SIM-MED-005", "Cloruro de sodio 0.9 %, solución inyectable 1000 ml"),
        ("SIM-MED-006", "Bencilpenicilina procaínica 800 000 UI, suspensión inyectable")
    ];

    private readonly ISender _sender;

    public MedicamentosModel(ISender sender)
    {
        _sender = sender;
    }

    [BindProperty(SupportsGet = true)]
    public string? Folio { get; set; }

    [BindProperty]
    public List<PartidaFormulario> Partidas { get; set; } = NuevasPartidas();

    [BindProperty]
    public string? Indicaciones { get; set; }

    [BindProperty]
    public bool ConfirmarPeseAAlergia { get; set; }

    [BindProperty]
    public string? JustificacionAlergia { get; set; }

    [BindProperty]
    public Guid? BorradorId { get; set; }

    public bool RequiereConfirmarAlergia { get; private set; }

    public string? MensajeAlergia { get; private set; }

    public List<ValidarAlergiasResponse> RevisionAlergias { get; } = [];

    public PrescribirMedicamentoResponse? Receta { get; private set; }

    public void OnGet()
    {
        Folio = Folio?.Trim();
    }

    public async Task<IActionResult> OnPostAlergiasAsync(CancellationToken cancellationToken)
    {
        ModelState.Clear();
        Completar();

        var elegidos = Partidas.Where(p => !string.IsNullOrWhiteSpace(p.Clave)).ToList();
        if (elegidos.Count == 0)
        {
            ModelState.AddModelError(string.Empty, "Elige al menos un medicamento para revisar alergias.");
            return Page();
        }

        foreach (var clave in elegidos.Select(partida => partida.Clave!))
        {
            var nombre = NombreDe(clave) ?? clave;
            var resultado = await EjecutarAsync(_sender, new ValidarAlergiasQuery(FolioActual(), nombre), cancellationToken);
            if (resultado is { Exito: true, Valor: not null })
            {
                RevisionAlergias.Add(resultado.Valor);
            }
        }

        return Page();
    }

    public async Task<IActionResult> OnPostPrescribirAsync(CancellationToken cancellationToken)
    {
        ModelState.Clear();
        Completar();

        var partidas = Partidas
            .Where(p => !string.IsNullOrWhiteSpace(p.Clave))
            .Select(p => new PartidaPrescripcion(
                p.Clave!.Trim(),
                p.Dosis?.Trim() ?? string.Empty,
                p.Via,
                p.Frecuencia?.Trim() ?? string.Empty,
                p.Cantidad))
            .ToList();

        var comando = new PrescribirMedicamentoCommand(
            FolioActual(),
            partidas,
            string.IsNullOrWhiteSpace(Indicaciones) ? null : Indicaciones.Trim(),
            ConfirmarPeseAAlergia,
            string.IsNullOrWhiteSpace(JustificacionAlergia) ? null : JustificacionAlergia.Trim(),
            BorradorId);

        var resultado = await EjecutarAsync(_sender, comando, cancellationToken);

        if (resultado is { Exito: false, CodigoError: "ALERGIA_DETECTADA" })
        {
            // No es un error de captura: se pide confirmar con justificación.
            ModelState.Clear();
            RequiereConfirmarAlergia = true;
            MensajeAlergia = resultado.MensajeError;
            return Page();
        }

        if (resultado is { Exito: true, Valor: not null })
        {
            Receta = resultado.Valor;

            if (Receta.PendienteEnvio)
            {
                // Se conserva lo capturado para reintentar con el mismo borrador.
                BorradorId = Receta.RecetaId;
            }
            else
            {
                Partidas = NuevasPartidas();
                Indicaciones = null;
                ConfirmarPeseAAlergia = false;
                JustificacionAlergia = null;
                BorradorId = null;
            }
        }

        return Page();
    }

    public static string? NombreDe(string clave) =>
        CuadroBasico.FirstOrDefault(c => string.Equals(c.Clave, clave, StringComparison.OrdinalIgnoreCase)).Nombre;

    private string FolioActual() => Folio?.Trim() ?? string.Empty;

    private void Completar()
    {
        while (Partidas.Count < PartidasEnPantalla)
        {
            Partidas.Add(new PartidaFormulario());
        }
    }

    private static List<PartidaFormulario> NuevasPartidas() =>
        Enumerable.Range(0, PartidasEnPantalla).Select(_ => new PartidaFormulario()).ToList();

    public sealed class PartidaFormulario
    {
        public string? Clave { get; set; }
        public string? Dosis { get; set; }
        public ViaAdministracion Via { get; set; } = ViaAdministracion.Intravenosa;
        public string? Frecuencia { get; set; }
        public int Cantidad { get; set; } = 1;
    }
}
