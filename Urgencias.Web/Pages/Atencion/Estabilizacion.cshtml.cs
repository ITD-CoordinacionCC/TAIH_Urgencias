using MediatR;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Estabilizacion.RegistrarManiobraEstabilizacion;
using Urgencias.Application.CasosUso.Procedimientos.RegistrarProcedimiento;
using Urgencias.Domain.Enums;
using Urgencias.Web.Front;

namespace Urgencias.Web.Pages.Atencion;

/// <summary>
/// Pantalla de B en el front (enfermería y médico): CU14 maniobras de estabilización y CU17 procedimientos.
/// Usa los Commands de B tal cual; las reglas y validaciones son las mismas de la API.
/// </summary>
public sealed class EstabilizacionModel : PaginaUrgenciasModel
{
    private readonly ISender _sender;

    public EstabilizacionModel(ISender sender)
    {
        _sender = sender;
    }

    [BindProperty(SupportsGet = true)]
    public string? Folio { get; set; }

    [BindProperty]
    public DatosManiobra Maniobra { get; set; } = new();

    [BindProperty]
    public DatosProcedimiento Procedimiento { get; set; } = new();

    public RegistrarManiobraEstabilizacionResponse? ManiobraRegistrada { get; private set; }

    public RegistrarProcedimientoResponse? ProcedimientoRegistrado { get; private set; }

    public void OnGet()
    {
        Folio = Folio?.Trim();
        Maniobra.Inicio = HoraFront.AhoraLocal();
    }

    public async Task<IActionResult> OnPostManiobraAsync(CancellationToken cancellationToken)
    {
        ModelState.Clear();

        var comando = new RegistrarManiobraEstabilizacionCommand(
            Folio?.Trim() ?? string.Empty,
            Maniobra.Tipo,
            HoraFront.DesdeLocal(Maniobra.Inicio ?? HoraFront.AhoraLocal()),
            Maniobra.Resultado,
            Maniobra.Fin is { } fin ? HoraFront.DesdeLocal(fin) : null,
            Maniobra.CodigoActivado,
            Vacio(Maniobra.Observaciones));

        var resultado = await EjecutarAsync(_sender, comando, cancellationToken);
        if (resultado is { Exito: true })
        {
            ManiobraRegistrada = resultado.Valor;
            Maniobra = new DatosManiobra { Inicio = HoraFront.AhoraLocal() };
        }

        return Page();
    }

    public async Task<IActionResult> OnPostProcedimientoAsync(CancellationToken cancellationToken)
    {
        ModelState.Clear();

        var comando = new RegistrarProcedimientoCommand(
            Folio?.Trim() ?? string.Empty,
            Procedimiento.Tipo,
            Vacio(Procedimiento.Descripcion),
            Vacio(Procedimiento.RegionAnatomica),
            Vacio(Procedimiento.Observaciones));

        var resultado = await EjecutarAsync(_sender, comando, cancellationToken);
        if (resultado is { Exito: true })
        {
            ProcedimientoRegistrado = resultado.Valor;
            Procedimiento = new DatosProcedimiento();
        }

        Maniobra.Inicio ??= HoraFront.AhoraLocal();
        return Page();
    }

    private static string? Vacio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    public sealed class DatosManiobra
    {
        public TipoManiobraEstabilizacion Tipo { get; set; } = TipoManiobraEstabilizacion.Oxigenoterapia;
        public DateTime? Inicio { get; set; }
        public DateTime? Fin { get; set; }
        public ResultadoManiobra Resultado { get; set; } = ResultadoManiobra.Estabilizado;
        public CodigoActivado CodigoActivado { get; set; } = CodigoActivado.Ninguno;
        public string? Observaciones { get; set; }
    }

    public sealed class DatosProcedimiento
    {
        public TipoProcedimiento Tipo { get; set; } = TipoProcedimiento.CanalizacionVenosa;
        public string? Descripcion { get; set; }
        public string? RegionAnatomica { get; set; }
        public string? Observaciones { get; set; }
    }
}
