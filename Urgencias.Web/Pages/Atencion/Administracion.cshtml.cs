using MediatR;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Medicamentos.RegistrarAdministracionMedicamento;
using Urgencias.Domain.Enums;
using Urgencias.Web.Front;

namespace Urgencias.Web.Pages.Atencion;

/// <summary>Pantalla de B en el front (solo enfermería): CU20 registrar la administración de un medicamento.</summary>
public sealed class AdministracionModel : PaginaUrgenciasModel
{
    private readonly ISender _sender;

    public AdministracionModel(ISender sender)
    {
        _sender = sender;
    }

    [BindProperty(SupportsGet = true)]
    public string? Folio { get; set; }

    [BindProperty]
    public string? Medicamento { get; set; }

    [BindProperty]
    public decimal Dosis { get; set; }

    [BindProperty]
    public UnidadDosis Unidad { get; set; } = UnidadDosis.Mg;

    [BindProperty]
    public ViaAdministracion Via { get; set; } = ViaAdministracion.Intravenosa;

    [BindProperty]
    public DateTime? HoraAdministracion { get; set; }

    [BindProperty]
    public string? ClaveCuadroBasico { get; set; }

    [BindProperty]
    public string? Observaciones { get; set; }

    public RegistrarAdministracionMedicamentoResponse? Registrada { get; private set; }

    public void OnGet()
    {
        Folio = Folio?.Trim();
        HoraAdministracion = HoraFront.AhoraLocal();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        ModelState.Clear();

        var comando = new RegistrarAdministracionMedicamentoCommand(
            Folio?.Trim() ?? string.Empty,
            Medicamento?.Trim() ?? string.Empty,
            Dosis,
            Unidad,
            Via,
            HoraFront.DesdeLocal(HoraAdministracion ?? HoraFront.AhoraLocal()),
            string.IsNullOrWhiteSpace(ClaveCuadroBasico) ? null : ClaveCuadroBasico.Trim(),
            string.IsNullOrWhiteSpace(Observaciones) ? null : Observaciones.Trim());

        var resultado = await EjecutarAsync(_sender, comando, cancellationToken);
        if (resultado is { Exito: true })
        {
            Registrada = resultado.Valor;
            Medicamento = null;
            Dosis = 0;
            ClaveCuadroBasico = null;
            Observaciones = null;
            HoraAdministracion = HoraFront.AhoraLocal();
        }

        return Page();
    }
}
