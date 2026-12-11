using MediatR;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Recepcion.RegistrarIngresoUrgencias;
using Urgencias.Application.CasosUso.Recepcion.RegistrarPacienteNoIdentificado;
using Urgencias.Application.CasosUso.Recepcion.ValidarDerechohabiencia;
using Urgencias.Domain.Enums;
using Urgencias.Web.Front;

namespace Urgencias.Web.Pages.Recepcion;

/// <summary>
/// Recepción en el front (solo URG_RECEPCIONISTA):
/// - Paciente identificado: CU02 valida derechohabiencia con Trabajo Social y, si es vigente, CU03 registra el ingreso.
/// - Paciente no identificado: CU04 genera folio y UUID provisionales y avisa a Trabajo Social.
/// Las reglas y validaciones son las mismas de la API (MediatR).
/// </summary>
public sealed class RegistrarModel : PaginaUrgenciasModel
{
    private readonly ISender _sender;

    public RegistrarModel(ISender sender)
    {
        _sender = sender;
    }

    [BindProperty]
    public DatosIngreso Ingreso { get; set; } = new();

    [BindProperty]
    public DatosNoIdentificado NoIdentificado { get; set; } = new();

    public ValidarDerechohabienciaResponse? Validacion { get; private set; }

    public RegistrarIngresoUrgenciasResponse? IngresoRegistrado { get; private set; }

    public RegistrarPacienteNoIdentificadoResponse? IngresoProvisional { get; private set; }

    public void OnGet()
    {
        // Solo muestra los formularios vacíos.
    }

    public async Task<IActionResult> OnPostIngresoAsync(CancellationToken cancellationToken)
    {
        // Cada formulario se valida con su propio Command; los errores de enlace del otro formulario no cuentan.
        ModelState.Clear();

        if (!Guid.TryParse(Ingreso.PacienteUuid?.Trim(), out var pacienteUuid) || pacienteUuid == Guid.Empty)
        {
            ModelState.AddModelError(string.Empty, "Escribe el UUID del paciente (formato xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx).");
            return Page();
        }

        var validacion = await EjecutarAsync(_sender, new ValidarDerechohabienciaCommand(pacienteUuid), cancellationToken);
        if (validacion is not { Exito: true, Valor: not null })
        {
            return Page();
        }

        Validacion = validacion.Valor;
        if (!Validacion.IngresoPermitido)
        {
            ModelState.AddModelError(string.Empty,
                $"No se puede registrar el ingreso: derechohabiencia {Validacion.Estado}. {Validacion.MotivoRechazo}".Trim());
            return Page();
        }

        var comando = new RegistrarIngresoUrgenciasCommand(
            pacienteUuid,
            Ingreso.MotivoConsulta?.Trim() ?? string.Empty,
            Ingreso.FormaLlegada,
            Ingreso.TipoDerechohabiente,
            Vacio(Ingreso.ResponsableNombre),
            Vacio(Ingreso.ResponsableTelefono),
            Vacio(Ingreso.ResponsableParentesco));

        var resultado = await EjecutarAsync(_sender, comando, cancellationToken);
        if (resultado is { Exito: true })
        {
            IngresoRegistrado = resultado.Valor;
            Ingreso = new DatosIngreso();
        }

        return Page();
    }

    public async Task<IActionResult> OnPostNoIdentificadoAsync(CancellationToken cancellationToken)
    {
        ModelState.Clear();

        var comando = new RegistrarPacienteNoIdentificadoCommand(
            NoIdentificado.MotivoConsulta?.Trim() ?? string.Empty,
            NoIdentificado.DescripcionFisica?.Trim() ?? string.Empty,
            NoIdentificado.FormaLlegada,
            Vacio(NoIdentificado.SexoAparente),
            NoIdentificado.EdadEstimadaAnios);

        var resultado = await EjecutarAsync(_sender, comando, cancellationToken);
        if (resultado is { Exito: true })
        {
            IngresoProvisional = resultado.Valor;
            NoIdentificado = new DatosNoIdentificado();
        }

        return Page();
    }

    private static string? Vacio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    public sealed class DatosIngreso
    {
        public string? PacienteUuid { get; set; }
        public string? MotivoConsulta { get; set; }
        public FormaLlegada FormaLlegada { get; set; } = FormaLlegada.PropioPie;
        public TipoDerechohabiente TipoDerechohabiente { get; set; } = TipoDerechohabiente.Trabajador;
        public string? ResponsableNombre { get; set; }
        public string? ResponsableTelefono { get; set; }
        public string? ResponsableParentesco { get; set; }
    }

    public sealed class DatosNoIdentificado
    {
        public string? MotivoConsulta { get; set; }
        public string? DescripcionFisica { get; set; }
        public FormaLlegada FormaLlegada { get; set; } = FormaLlegada.Ambulancia;
        public string? SexoAparente { get; set; }
        public int? EdadEstimadaAnios { get; set; }
    }
}
