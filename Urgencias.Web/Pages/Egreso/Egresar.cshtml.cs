using MediatR;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Egreso.EgresarPaciente;
using Urgencias.Domain.Enums;
using Urgencias.Web.Front;

namespace Urgencias.Web.Pages.Egreso;

/// <summary>CU26 en el front (solo médico): egresar al paciente y mandar el reporte a Expediente (CU29).</summary>
public sealed class EgresarModel : PaginaUrgenciasModel
{
    private readonly ISender _sender;

    public EgresarModel(ISender sender)
    {
        _sender = sender;
    }

    [BindProperty(SupportsGet = true)]
    public string? Folio { get; set; }

    [BindProperty]
    public DatosEgreso Datos { get; set; } = new();

    public EgresarPacienteResponse? Respuesta { get; private set; }

    public void OnGet()
    {
        Folio = Folio?.Trim();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        ModelState.Clear();

        var esDefuncion = Datos.Tipo == TipoEgreso.Defuncion;
        var comando = new EgresarPacienteCommand(
            Folio?.Trim() ?? string.Empty,
            Datos.Tipo,
            Vacio(Datos.IndicacionesEgreso),
            Vacio(Datos.UnidadDestino),
            Vacio(Datos.FolioDestino),
            esDefuncion && Datos.FechaHoraDefuncion is { } local ? HoraMexico(local) : null,
            esDefuncion ? Vacio(Datos.CausaDefuncionCie10)?.ToUpperInvariant() : null,
            Vacio(Datos.Observaciones));

        var resultado = await EjecutarAsync(_sender, comando, cancellationToken);
        if (resultado is { Exito: true })
        {
            Respuesta = resultado.Valor;
        }

        return Page();
    }

    /// <summary>El campo datetime-local llega sin zona: se interpreta como hora de México.</summary>
    private static DateTimeOffset HoraMexico(DateTime local)
    {
        TimeZoneInfo zona;
        try
        {
            zona = TimeZoneInfo.FindSystemTimeZoneById("America/Mexico_City");
        }
        catch (TimeZoneNotFoundException)
        {
            zona = TimeZoneInfo.CreateCustomTimeZone("Mexico-UTC-6", TimeSpan.FromHours(-6), "México", "México");
        }

        var sinZona = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        return new DateTimeOffset(sinZona, zona.GetUtcOffset(sinZona));
    }

    private static string? Vacio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    public sealed class DatosEgreso
    {
        public TipoEgreso Tipo { get; set; } = TipoEgreso.AltaDomicilio;
        public string? IndicacionesEgreso { get; set; }
        public string? UnidadDestino { get; set; }
        public string? FolioDestino { get; set; }
        public DateTime? FechaHoraDefuncion { get; set; }
        public string? CausaDefuncionCie10 { get; set; }
        public string? Observaciones { get; set; }
    }
}
