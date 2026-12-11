using System.Text;
using Urgencias.Application.CasosUso.Traslado.EnviarSolicitudPiso;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.ModulosExternos.Contratos;

/// <summary>
/// Reporte de atención de urgencias que se manda a Expediente Clínico al egresar (CU29).
/// Si el egreso es por defunción, lleva los datos de EXP-8.
/// [Suposición]: formato propuesto por Urgencias el 10 dic; se ajusta cuando Expediente confirme.
/// Las fechas van en UTC aquí; el cliente HTTP las convierte a hora local sin zona (contrato del hospital).
/// </summary>
public sealed record ReporteAtencionUrgencias(
    Guid ClaveOrigen,
    string FolioReferencia,
    Guid PacienteUuid,
    Guid? MedicoResponsableUuid,
    DateTimeOffset FechaIngresoUtc,
    DateTimeOffset FechaEgresoUtc,
    string MotivoConsulta,
    string? PrioridadTriage,
    string TipoEgreso,
    IReadOnlyList<DiagnosticoContrato> Diagnosticos,
    SignosVitalesReporte? SignosVitales,
    NotaInicialReporte? NotaInicial,
    IReadOnlyList<NotaEvolucionReporte> NotasEvolucion,
    IReadOnlyList<ProcedimientoReporte> Procedimientos,
    string? IndicacionesEgreso,
    string? UnidadDestino,
    string? FolioDestino,
    DefuncionReporte? Defuncion);

/// <summary>Últimos signos vitales. Urgencias no registra peso ni talla.</summary>
public sealed record SignosVitalesReporte(
    int PresionSistolica,
    int PresionDiastolica,
    int FrecuenciaCardiaca,
    int FrecuenciaRespiratoria,
    decimal Temperatura,
    int SaturacionOxigeno,
    int? Glucosa,
    int EscalaGlasgow,
    int EscalaDolor,
    DateTimeOffset FechaUtc);

public sealed record NotaInicialReporte(
    string ResumenInterrogatorio,
    string ExploracionFisica,
    string? EstadoMental,
    string? ResultadosEstudios,
    string PlanTratamiento,
    string Pronostico,
    DateTimeOffset FechaUtc);

public sealed record NotaEvolucionReporte(
    string Evolucion,
    string? ResultadosEstudios,
    string PlanTratamiento,
    string Pronostico,
    DateTimeOffset FechaUtc);

public sealed record ProcedimientoReporte(string Tipo, string? Descripcion, DateTimeOffset FechaUtc);

/// <summary>EXP-8: datos de la defunción.</summary>
public sealed record DefuncionReporte(
    DateTimeOffset FechaHoraDefuncionUtc,
    string CausaDirectaCie10,
    string CausaDirectaDescripcion,
    Guid? MedicoCertificaUuid,
    string? Observaciones);

/// <summary>Respuesta de Expediente al recibir el reporte.</summary>
public sealed record AcuseReporteExpediente(string? FolioDocumento, string Estado);

/// <summary>Arma el reporte de atención a partir de lo registrado en el ingreso (CU29).</summary>
public static class ReporteAtencionMapeo
{
    public static ReporteAtencionUrgencias Construir(IngresoUrgencias ingreso)
    {
        ArgumentNullException.ThrowIfNull(ingreso);
        var egreso = ingreso.Egreso
            ?? throw new InvalidOperationException("El reporte de atención solo se arma para folios egresados.");

        var signos = ingreso.SignosVitales.MaxBy(s => s.FechaRegistroUtc);

        return new ReporteAtencionUrgencias(
            egreso.ClaveOrigenReporte,
            ingreso.Folio,
            ingreso.PacienteUuid,
            egreso.PersonalUuid ?? ingreso.Valoracion?.MedicoPersonalUuid,
            ingreso.HoraLlegadaUtc,
            egreso.FechaEgresoUtc,
            ingreso.MotivoConsulta,
            ingreso.PrioridadActual?.ToString().ToUpperInvariant(),
            Codigo(egreso.Tipo.ToString()),
            EnviarSolicitudPisoHandler.ConvertirDiagnosticos(ingreso.Diagnosticos),
            signos is null ? null : new SignosVitalesReporte(
                signos.PresionSistolicaMmHg,
                signos.PresionDiastolicaMmHg,
                signos.FrecuenciaCardiacaLpm,
                signos.FrecuenciaRespiratoriaRpm,
                signos.TemperaturaCelsius,
                signos.SaturacionOxigenoPorcentaje,
                signos.GlucosaMgDl,
                signos.EscalaGlasgow,
                signos.EscalaDolorEva,
                signos.FechaRegistroUtc),
            ingreso.NotaInicial is { } n
                ? new NotaInicialReporte(n.ResumenInterrogatorio, n.ExploracionFisica, n.EstadoMental,
                    n.ResultadosEstudios, n.PlanTratamiento, n.Pronostico, n.FechaRegistroUtc)
                : null,
            ingreso.NotasEvolucion
                .OrderBy(e => e.FechaRegistroUtc)
                .Select(e => new NotaEvolucionReporte(e.Evolucion, e.ResultadosEstudios, e.PlanTratamiento, e.Pronostico, e.FechaRegistroUtc))
                .ToList(),
            ingreso.Procedimientos
                .OrderBy(p => p.FechaRegistroUtc)
                .Select(p => new ProcedimientoReporte(Codigo(p.Tipo.ToString()), p.Descripcion, p.FechaRegistroUtc))
                .ToList(),
            egreso.IndicacionesEgreso,
            egreso.UnidadDestino,
            egreso.FolioDestino,
            egreso.Defuncion is { } d
                ? new DefuncionReporte(d.FechaHoraDefuncionUtc, d.CausaDirectaCie10, d.CausaDirectaDescripcion, egreso.PersonalUuid, d.Observaciones)
                : null);
    }

    /// <summary>"TrasladoPiso" → "TRASLADO_PISO" (formato de los catálogos entre módulos).</summary>
    public static string Codigo(string nombreEnum)
    {
        var sb = new StringBuilder(nombreEnum.Length + 8);
        for (var i = 0; i < nombreEnum.Length; i++)
        {
            var c = nombreEnum[i];
            if (i > 0 && char.IsUpper(c))
            {
                sb.Append('_');
            }

            sb.Append(char.ToUpperInvariant(c));
        }

        return sb.ToString();
    }
}
