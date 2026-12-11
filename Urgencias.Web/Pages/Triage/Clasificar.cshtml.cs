using MediatR;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Triage.AsignarPacienteAConsultorio;
using Urgencias.Application.CasosUso.Triage.ClasificarPrioridad;
using Urgencias.Application.CasosUso.Triage.RegistrarSignosVitales;
using Urgencias.Domain.Enums;
using Urgencias.Web.Front;

namespace Urgencias.Web.Pages.Triage;

/// <summary>
/// Triage en el front (enfermería y médico), en un solo formulario:
/// CU07 signos vitales → CU08 prioridad (o reclasificación) → CU09 consultorio, si CU08 no lo asignó ya.
/// Si un paso falla se detiene y muestra el error; lo que ya se guardó queda guardado.
/// </summary>
public sealed class ClasificarModel : PaginaUrgenciasModel
{
    private readonly ISender _sender;

    public ClasificarModel(ISender sender)
    {
        _sender = sender;
    }

    [BindProperty(SupportsGet = true)]
    public string? Folio { get; set; }

    [BindProperty]
    public DatosTriage Datos { get; set; } = new();

    public ClasificarPrioridadResponse? Clasificacion { get; private set; }

    public AsignarPacienteAConsultorioResponse? Asignacion { get; private set; }

    public void OnGet()
    {
        Folio = Folio?.Trim();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        ModelState.Clear();
        var folio = Folio?.Trim() ?? string.Empty;

        var signos = new RegistrarSignosVitalesCommand(
            folio,
            Datos.PresionSistolica,
            Datos.PresionDiastolica,
            Datos.FrecuenciaCardiaca,
            Datos.FrecuenciaRespiratoria,
            Datos.Temperatura,
            Datos.Saturacion,
            Datos.Glucosa,
            Datos.Dolor,
            Datos.Glasgow,
            string.IsNullOrWhiteSpace(Datos.Observaciones) ? null : Datos.Observaciones.Trim());

        var resultadoSignos = await EjecutarAsync(_sender, signos, cancellationToken);
        if (resultadoSignos is not { Exito: true })
        {
            return Page();
        }

        var clasificacion = await EjecutarAsync(
            _sender,
            new ClasificarPrioridadCommand(folio, Datos.Prioridad, Datos.Justificacion?.Trim() ?? string.Empty),
            cancellationToken);
        if (clasificacion is not { Exito: true, Valor: not null })
        {
            return Page();
        }

        Clasificacion = clasificacion.Valor;

        if (string.IsNullOrWhiteSpace(Clasificacion.ConsultorioAsignadoId))
        {
            var asignacion = await EjecutarAsync(_sender, new AsignarPacienteAConsultorioCommand(folio), cancellationToken);
            if (asignacion is { Exito: true })
            {
                Asignacion = asignacion.Valor;
            }
        }

        return Page();
    }

    /// <summary>Valores iniciales normales de un adulto para capturar más rápido; la enfermera los corrige.</summary>
    public sealed class DatosTriage
    {
        public int PresionSistolica { get; set; } = 120;
        public int PresionDiastolica { get; set; } = 80;
        public int FrecuenciaCardiaca { get; set; } = 80;
        public int FrecuenciaRespiratoria { get; set; } = 16;
        public decimal Temperatura { get; set; } = 36.5m;
        public int Saturacion { get; set; } = 97;
        public int? Glucosa { get; set; }
        public int Dolor { get; set; }
        public int Glasgow { get; set; } = 15;
        public string? Observaciones { get; set; }
        public PrioridadTriage Prioridad { get; set; } = PrioridadTriage.Verde;
        public string? Justificacion { get; set; }
    }
}
