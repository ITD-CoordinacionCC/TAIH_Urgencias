using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Infrastructure.ModulosExternos.Http;

/// <summary>
/// Cliente HTTP del reporte de atención hacia Expediente Clínico (equipo 9), CU29 / EXP-8.
/// [Suposición]: POST /api/externa/v1/reportes-urgencias con el formato propuesto por Urgencias el 10 dic;
/// se ajusta cuando Expediente confirme. Token, 5 s, reintentos y registro previo vienen de la base.
/// Las fechas se mandan en hora local de México sin zona (yyyy-MM-ddTHH:mm:ss), como pide el contrato.
/// </summary>
public sealed class ExpedienteReportesClienteHttp : ClienteModuloExternoHttpBase, IExpedienteReportesCliente
{
    public const string Ruta = "/api/externa/v1/reportes-urgencias";
    private const string FormatoFechaLocal = "yyyy-MM-dd'T'HH:mm:ss";

    private static readonly TimeZoneInfo ZonaMexico = ObtenerZonaMexico();

    public ExpedienteReportesClienteHttp(
        IHttpClientFactory httpClientFactory,
        IGestorTokenModuloExterno gestorToken,
        ISolicitudExternaRepositorio solicitudRepositorio,
        IOptionsMonitor<OpcionesModulosExternos> opciones,
        ILogger<ExpedienteReportesClienteHttp> logger)
        : base(
            DepartamentoExterno.ExpedienteClinico,
            httpClientFactory,
            gestorToken,
            solicitudRepositorio,
            opciones,
            logger)
    {
    }

    public async Task<AcuseReporteExpediente> EnviarReporteAtencionAsync(
        ReporteAtencionUrgencias reporte,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reporte);

        var registro = new SolicitudExternaRegistro
        {
            ModuloOrigen = RolesUrgencias.CodigoModuloUrgencias,
            Modulo = DepartamentoExterno.ExpedienteClinico,
            UidOrigen = reporte.ClaveOrigen,
            PacienteUuid = reporte.PacienteUuid,
            FolioIngreso = reporte.FolioReferencia,
            Estado = EstadoSolicitudExternaRegistro.Pendiente
        };

        var (_, sobre) = await EnviarConRegistroPrevioAsync<object, Sobre<AtributosAcuse>>(
            registro,
            Ruta,
            CrearPayload(reporte),
            r => (r.Data?.Attributes?.FolioDocumento, EstadoSolicitudExternaRegistro.Enviada, r.Data?.Attributes?.Estado),
            cancellationToken);

        var a = sobre?.Data?.Attributes;
        return new AcuseReporteExpediente(a?.FolioDocumento, a?.Estado ?? "RECIBIDO");
    }

    /// <summary>JSON en el formato propuesto a Expediente (público para probarlo).</summary>
    public static object CrearPayload(ReporteAtencionUrgencias r) => new
    {
        data = new
        {
            type = "reporteAtencionUrgencias",
            attributes = new
            {
                moduloOrigen = RolesUrgencias.CodigoModuloUrgencias,
                claveOrigen = r.ClaveOrigen.ToString("D"),
                folioReferencia = r.FolioReferencia,
                pacienteUuid = r.PacienteUuid.ToString("D"),
                medicoResponsableUuid = r.MedicoResponsableUuid?.ToString("D"),
                fechaIngreso = Local(r.FechaIngresoUtc),
                fechaEgreso = Local(r.FechaEgresoUtc),
                motivoConsulta = r.MotivoConsulta,
                prioridadTriage = r.PrioridadTriage,
                tipoEgreso = r.TipoEgreso,
                diagnosticos = r.Diagnosticos.Select(d => new
                {
                    codigoCie10 = d.CodigoCie10,
                    descripcion = d.Descripcion,
                    tipo = d.Tipo,
                    certeza = d.Certeza
                }),
                signosVitales = r.SignosVitales is { } s
                    ? new
                    {
                        presionSistolica = s.PresionSistolica,
                        presionDiastolica = s.PresionDiastolica,
                        frecuenciaCardiaca = s.FrecuenciaCardiaca,
                        frecuenciaRespiratoria = s.FrecuenciaRespiratoria,
                        temperatura = s.Temperatura,
                        saturacionOxigeno = s.SaturacionOxigeno,
                        glucosa = s.Glucosa,
                        escalaGlasgow = s.EscalaGlasgow,
                        escalaDolor = s.EscalaDolor,
                        pesoKg = (decimal?)null,
                        tallaCm = (decimal?)null,
                        fecha = Local(s.FechaUtc)
                    }
                    : null,
                notaInicial = r.NotaInicial is { } n
                    ? new
                    {
                        resumenInterrogatorio = n.ResumenInterrogatorio,
                        exploracionFisica = n.ExploracionFisica,
                        estadoMental = n.EstadoMental,
                        resultadosEstudios = n.ResultadosEstudios,
                        planTratamiento = n.PlanTratamiento,
                        pronostico = n.Pronostico,
                        fecha = Local(n.FechaUtc)
                    }
                    : null,
                notasEvolucion = r.NotasEvolucion.Select(e => new
                {
                    fecha = Local(e.FechaUtc),
                    evolucion = e.Evolucion,
                    resultadosEstudios = e.ResultadosEstudios,
                    planTratamiento = e.PlanTratamiento,
                    pronostico = e.Pronostico
                }),
                procedimientos = r.Procedimientos.Select(p => new
                {
                    tipo = p.Tipo,
                    descripcion = p.Descripcion,
                    fecha = Local(p.FechaUtc)
                }),
                indicacionesEgreso = r.IndicacionesEgreso,
                unidadDestino = r.UnidadDestino,
                folioDestino = r.FolioDestino,
                defuncion = r.Defuncion is { } d
                    ? new
                    {
                        fechaHoraDefuncion = Local(d.FechaHoraDefuncionUtc),
                        causaDirecta = new { codigoCie10 = d.CausaDirectaCie10, descripcion = d.CausaDirectaDescripcion },
                        medicoCertificaUuid = d.MedicoCertificaUuid?.ToString("D"),
                        observaciones = d.Observaciones
                    }
                    : null
            }
        }
    };

    public static string Local(DateTimeOffset utc) =>
        TimeZoneInfo.ConvertTime(utc, ZonaMexico).ToString(FormatoFechaLocal, CultureInfo.InvariantCulture);

    private static TimeZoneInfo ObtenerZonaMexico()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("America/Mexico_City");
        }
        catch (TimeZoneNotFoundException)
        {
            // México no usa horario de verano desde 2022: UTC-6 fijo.
            return TimeZoneInfo.CreateCustomTimeZone("Mexico-UTC-6", TimeSpan.FromHours(-6), "México", "México");
        }
    }

    private sealed record Sobre<T>(DatosSobre<T>? Data);

    private sealed record DatosSobre<T>(string? Type, T? Attributes);

    private sealed record AtributosAcuse(string? FolioDocumento, string? Estado);
}
