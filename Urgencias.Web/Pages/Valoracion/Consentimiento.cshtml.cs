using MediatR;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Procedimientos.RegistrarConsentimientoInformado;
using Urgencias.Application.CasosUso.Traslado.ConsultarProcedimientosQuirofano;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Enums;
using Urgencias.Web.Front;

namespace Urgencias.Web.Pages.Valoracion;

/// <summary>
/// Pantalla de B en el front (solo médico): CU16 registrar la carta de consentimiento informado (NOM-004).
/// El médico, la institución, el título y la fecha los pone el sistema. La carta debe estar firmada en papel.
/// </summary>
public sealed class ConsentimientoModel : PaginaUrgenciasModel
{
    private readonly ISender _sender;

    public ConsentimientoModel(ISender sender)
    {
        _sender = sender;
    }

    [BindProperty(SupportsGet = true)]
    public string? Folio { get; set; }

    [BindProperty]
    public DatosConsentimiento Datos { get; set; } = new();

    public IReadOnlyList<ProcedimientoQuirurgicoDto> Procedimientos { get; private set; } = [];

    public RegistrarConsentimientoInformadoResponse? Registrado { get; private set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        Folio = Folio?.Trim();
        await CargarCatalogoAsync(cancellationToken);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        ModelState.Clear();
        await CargarCatalogoAsync(cancellationToken);

        var comando = new RegistrarConsentimientoInformadoCommand(
            Folio?.Trim() ?? string.Empty,
            Datos.ClaveProcedimiento?.Trim() ?? string.Empty,
            Datos.ActoAutorizado?.Trim() ?? string.Empty,
            Datos.RiesgosYBeneficios?.Trim() ?? string.Empty,
            Datos.AutorizaContingencias,
            Datos.Otorgante,
            Datos.NombreOtorgante?.Trim() ?? string.Empty,
            Datos.Testigo1?.Trim() ?? string.Empty,
            Datos.Testigo2?.Trim() ?? string.Empty,
            Datos.Aceptado,
            Datos.FirmadoEnPapel,
            Vacio(Datos.Parentesco),
            Vacio(Datos.MotivoNoFirmaPaciente));

        var resultado = await EjecutarAsync(_sender, comando, cancellationToken);
        if (resultado is { Exito: true })
        {
            Registrado = resultado.Valor;
            Datos = new DatosConsentimiento();
        }

        return Page();
    }

    private async Task CargarCatalogoAsync(CancellationToken cancellationToken)
    {
        // El catálogo de Quirófano es una ayuda: si no responde, se escribe la clave a mano.
        try
        {
            var resultado = await _sender.Send(new ConsultarProcedimientosQuirofanoQuery(), cancellationToken);
            Procedimientos = resultado is { Exito: true, Valor: not null } ? resultado.Valor : [];
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested && ex is not OperationCanceledException)
        {
            Procedimientos = [];
        }
    }

    private static string? Vacio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    public sealed class DatosConsentimiento
    {
        public string? ClaveProcedimiento { get; set; }
        public string? ActoAutorizado { get; set; }
        public string? RiesgosYBeneficios { get; set; }
        public bool AutorizaContingencias { get; set; }
        public OtorganteConsentimiento Otorgante { get; set; } = OtorganteConsentimiento.Paciente;
        public string? NombreOtorgante { get; set; }
        public string? Parentesco { get; set; }
        public string? MotivoNoFirmaPaciente { get; set; }
        public string? Testigo1 { get; set; }
        public string? Testigo2 { get; set; }
        public bool Aceptado { get; set; } = true;
        public bool FirmadoEnPapel { get; set; }
    }
}
