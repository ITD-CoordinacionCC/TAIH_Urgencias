using System.ComponentModel.DataAnnotations;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Traslado.ConsultarProcedimientosQuirofano;
using Urgencias.Application.CasosUso.Traslado.EnviarSolicitudCirugia;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Enums;
using Urgencias.Web.Front;

namespace Urgencias.Web.Pages.Quirofano;

/// <summary>
/// CU24 en el front: el médico pide una cirugía urgente o de emergencia a Quirófano.
/// La validación real la hace el validador de MediatR (la misma que usa la API).
/// </summary>
public sealed class SolicitarModel : PaginaUrgenciasModel
{
    private readonly ISender _sender;

    public SolicitarModel(ISender sender)
    {
        _sender = sender;
    }

    [BindProperty]
    public DatosSolicitud Datos { get; set; } = new();

    public IReadOnlyList<ProcedimientoQuirurgicoDto> Procedimientos { get; private set; } = [];

    public EnviarSolicitudCirugiaResponse? Respuesta { get; private set; }

    public async Task OnGetAsync(string? folio, CancellationToken cancellationToken)
    {
        Datos.Folio = folio?.Trim() ?? string.Empty;
        await CargarCatalogoAsync(cancellationToken);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        await CargarCatalogoAsync(cancellationToken);

        if (!ModelState.IsValid)
        {
            return Page();
        }

        var comando = new EnviarSolicitudCirugiaCommand(
            Datos.Folio.Trim(),
            Datos.ClaveProcedimiento.Trim(),
            Datos.Diagnostico.Trim(),
            Datos.Cie10.Trim(),
            Datos.TipoCirugia,
            Datos.RequiereSangre,
            Datos.RequiereSangre ? Datos.ComponenteSangre : null,
            Datos.RequiereSangre ? Datos.UnidadesSangre : null);

        var resultado = await EjecutarAsync(_sender, comando, cancellationToken);
        if (resultado is { Exito: true })
        {
            Respuesta = resultado.Valor;
        }

        return Page();
    }

    private async Task CargarCatalogoAsync(CancellationToken cancellationToken)
    {
        // El catálogo no debe bloquear la pantalla: si falla, se puede escribir la clave a mano.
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

    public sealed class DatosSolicitud
    {
        [Required(ErrorMessage = "El folio de ingreso es obligatorio.")]
        [StringLength(30)]
        [Display(Name = "Folio de ingreso")]
        public string Folio { get; set; } = string.Empty;

        [Required(ErrorMessage = "Elige el procedimiento.")]
        [StringLength(30)]
        [Display(Name = "Procedimiento")]
        public string ClaveProcedimiento { get; set; } = string.Empty;

        [Required(ErrorMessage = "El diagnóstico es obligatorio.")]
        [StringLength(500)]
        [Display(Name = "Diagnóstico")]
        public string Diagnostico { get; set; } = string.Empty;

        [Required(ErrorMessage = "El código CIE-10 es obligatorio.")]
        [StringLength(10)]
        [Display(Name = "CIE-10")]
        public string Cie10 { get; set; } = string.Empty;

        [Display(Name = "Tipo de cirugía")]
        public TipoCirugia TipoCirugia { get; set; } = TipoCirugia.Urgente;

        [Display(Name = "La cirugía requiere sangre")]
        public bool RequiereSangre { get; set; }

        [Display(Name = "Componente")]
        public string? ComponenteSangre { get; set; }

        [Range(1, 20, ErrorMessage = "Las unidades deben estar entre 1 y 20.")]
        [Display(Name = "Unidades")]
        public int? UnidadesSangre { get; set; }
    }
}
