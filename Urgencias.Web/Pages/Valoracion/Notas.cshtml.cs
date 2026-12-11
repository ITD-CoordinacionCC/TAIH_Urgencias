using MediatR;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Atencion.RegistrarNotaEvolucion;
using Urgencias.Application.CasosUso.Valoracion.RegistrarNotaInicial;
using Urgencias.Web.Front;

namespace Urgencias.Web.Pages.Valoracion;

/// <summary>
/// Notas médicas en el front (solo médico): CU12 nota inicial (una por folio) y CU27 notas de evolución.
/// El sistema agrega fecha, últimos signos vitales y diagnósticos; el médico captura el texto clínico.
/// </summary>
public sealed class NotasModel : PaginaUrgenciasModel
{
    private readonly ISender _sender;

    public NotasModel(ISender sender)
    {
        _sender = sender;
    }

    [BindProperty(SupportsGet = true)]
    public string? Folio { get; set; }

    [BindProperty]
    public DatosNotaInicial Inicial { get; set; } = new();

    [BindProperty]
    public DatosEvolucion Evolucion { get; set; } = new();

    public RegistrarNotaInicialResponse? NotaInicialRegistrada { get; private set; }

    public RegistrarNotaEvolucionResponse? EvolucionRegistrada { get; private set; }

    public void OnGet()
    {
        Folio = Folio?.Trim();
    }

    public async Task<IActionResult> OnPostInicialAsync(CancellationToken cancellationToken)
    {
        ModelState.Clear();

        var comando = new RegistrarNotaInicialCommand(
            Folio?.Trim() ?? string.Empty,
            Inicial.ResumenInterrogatorio?.Trim() ?? string.Empty,
            Inicial.ExploracionFisica?.Trim() ?? string.Empty,
            Inicial.PlanTratamiento?.Trim() ?? string.Empty,
            Inicial.Pronostico?.Trim() ?? string.Empty,
            Vacio(Inicial.EstadoMental),
            Vacio(Inicial.ResultadosEstudios));

        var resultado = await EjecutarAsync(_sender, comando, cancellationToken);
        if (resultado is { Exito: true })
        {
            NotaInicialRegistrada = resultado.Valor;
            Inicial = new DatosNotaInicial();
        }

        return Page();
    }

    public async Task<IActionResult> OnPostEvolucionAsync(CancellationToken cancellationToken)
    {
        ModelState.Clear();

        var comando = new RegistrarNotaEvolucionCommand(
            Folio?.Trim() ?? string.Empty,
            Evolucion.Evolucion?.Trim() ?? string.Empty,
            Evolucion.PlanTratamiento?.Trim() ?? string.Empty,
            Evolucion.Pronostico?.Trim() ?? string.Empty,
            Vacio(Evolucion.ResultadosEstudios));

        var resultado = await EjecutarAsync(_sender, comando, cancellationToken);
        if (resultado is { Exito: true })
        {
            EvolucionRegistrada = resultado.Valor;
            Evolucion = new DatosEvolucion();
        }

        return Page();
    }

    private static string? Vacio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    public sealed class DatosNotaInicial
    {
        public string? ResumenInterrogatorio { get; set; }
        public string? ExploracionFisica { get; set; }
        public string? EstadoMental { get; set; }
        public string? ResultadosEstudios { get; set; }
        public string? PlanTratamiento { get; set; }
        public string? Pronostico { get; set; }
    }

    public sealed class DatosEvolucion
    {
        public string? Evolucion { get; set; }
        public string? ResultadosEstudios { get; set; }
        public string? PlanTratamiento { get; set; }
        public string? Pronostico { get; set; }
    }
}
