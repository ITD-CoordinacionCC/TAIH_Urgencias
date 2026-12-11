using MediatR;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Valoracion.BuscarDiagnosticosCie10;
using Urgencias.Application.CasosUso.Valoracion.IniciarValoracionMedica;
using Urgencias.Application.CasosUso.Valoracion.RegistrarDiagnostico;
using Urgencias.Domain.Enums;
using Urgencias.Web.Front;

namespace Urgencias.Web.Pages.Valoracion;

/// <summary>
/// Valoración en el front (solo médico):
/// CU11 iniciar valoración (trae antecedentes de Expediente) y CU13 registrar diagnósticos CIE-10,
/// con buscador del catálogo. Con al menos un diagnóstico ya se puede enviar a Piso (CU25) o pedir cirugía (CU24).
/// </summary>
public sealed class AtenderModel : PaginaUrgenciasModel
{
    private readonly ISender _sender;

    public AtenderModel(ISender sender)
    {
        _sender = sender;
    }

    [BindProperty(SupportsGet = true)]
    public string? Folio { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Buscar { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Codigo { get; set; }

    [BindProperty]
    public TipoDiagnostico Tipo { get; set; } = TipoDiagnostico.Principal;

    [BindProperty]
    public CertezaDiagnostico Certeza { get; set; } = CertezaDiagnostico.Presuntivo;

    [BindProperty]
    public string? Observaciones { get; set; }

    public IReadOnlyList<DiagnosticoCie10Dto> Resultados { get; private set; } = [];

    public IniciarValoracionMedicaResponse? Valoracion { get; private set; }

    public RegistrarDiagnosticoResponse? DiagnosticoRegistrado { get; private set; }

    public string? Aviso { get; private set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        Folio = Folio?.Trim();
        Codigo = Codigo?.Trim().ToUpperInvariant();

        if (!string.IsNullOrWhiteSpace(Buscar))
        {
            var busqueda = await EjecutarAsync(_sender, new BuscarDiagnosticosCie10Query(Buscar.Trim()), cancellationToken);
            if (busqueda is { Exito: true, Valor: not null })
            {
                Resultados = busqueda.Valor;
            }
        }
    }

    public async Task<IActionResult> OnPostIniciarAsync(CancellationToken cancellationToken)
    {
        ModelState.Clear();

        var resultado = await EjecutarAsync(
            _sender, new IniciarValoracionMedicaCommand(Folio?.Trim() ?? string.Empty), cancellationToken);

        if (resultado is { Exito: true })
        {
            Valoracion = resultado.Valor;
        }
        else if (resultado?.CodigoError == "VALORACION_YA_INICIADA")
        {
            // No es un error para el médico: puede seguir con el diagnóstico.
            ModelState.Clear();
            Aviso = resultado.MensajeError;
        }

        return Page();
    }

    public async Task<IActionResult> OnPostDiagnosticoAsync(CancellationToken cancellationToken)
    {
        ModelState.Clear();

        var comando = new RegistrarDiagnosticoCommand(
            Folio?.Trim() ?? string.Empty,
            Codigo?.Trim().ToUpperInvariant() ?? string.Empty,
            Tipo,
            Certeza,
            string.IsNullOrWhiteSpace(Observaciones) ? null : Observaciones.Trim());

        var resultado = await EjecutarAsync(_sender, comando, cancellationToken);
        if (resultado is { Exito: true })
        {
            DiagnosticoRegistrado = resultado.Valor;
            Codigo = null;
            Observaciones = null;
            Tipo = TipoDiagnostico.Secundario;
        }

        return Page();
    }
}
