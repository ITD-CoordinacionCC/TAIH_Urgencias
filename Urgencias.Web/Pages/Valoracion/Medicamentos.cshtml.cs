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

    /// <summary>Claves CNIS alineadas al catálogo de Farmacia (también admitidas por el simulador).</summary>
    public static readonly IReadOnlyList<(string Clave, string Nombre)> CuadroBasico =
    [
        ("010000010400", "Paracetamol 500 mg, tableta"),
        ("010000061100", "Epinefrina 1 mg / 1 mL, solución inyectable"),
        ("010000104200", "Metformina 850 mg, tableta"),
        ("010000024200", "Propofol 200 mg / 20 mL, emulsión inyectable"),
        ("010000210200", "Morfina (Sulfato) 10 mg / 1 mL, solución inyectable"),
        ("010000415000", "Insulina Glargina 100 UI / mL, pluma prellenada"),
        ("010000382000", "Albúmina Humana 20%, frasco 50 mL")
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
