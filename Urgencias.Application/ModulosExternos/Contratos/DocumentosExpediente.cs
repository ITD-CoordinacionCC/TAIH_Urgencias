using Urgencias.Application.CasosUso.Traslado.EnviarSolicitudPiso;
using Urgencias.Domain.Entidades;

namespace Urgencias.Application.ModulosExternos.Contratos;

/// <summary>
/// Documento para Expediente (EXP-5, POST /api/documentos-clinicos), contrato confirmado el 10 dic:
/// afuera van moduloOrigen, folioReferencia, pacienteUuid, tipoDocumento, autorPersonalUuid y fechaHora;
/// lo demás va en "contenido". La llave única es moduloOrigen + folioReferencia (repetirlo responde 200).
/// </summary>
public sealed record DocumentoClinicoExpediente(
    string FolioReferencia,
    Guid PacienteUuid,
    string TipoDocumento,
    string? TipoNota,
    Guid? AutorPersonalUuid,
    DateTimeOffset FechaHoraUtc,
    object Contenido);

/// <summary>Defunción para Expediente (EXP-8, POST /api/fallecimientos). 409 = ya estaba registrada.</summary>
public sealed record FallecimientoExpediente(
    string FolioReferencia,
    Guid PacienteUuid,
    DateTimeOffset FechaHoraFallecimientoUtc,
    string CausaCie10,
    string? CausaDescripcion,
    Guid? MedicoCertificaPersonalUuid,
    string? Observaciones);

/// <summary>Respuesta de Expediente: 201 o 200 con folioDocumento y estado (FIRMADO).</summary>
public sealed record AcuseDocumentoExpediente(string FolioReferencia, string? FolioDocumento, string Estado);

/// <summary>Lo que se manda al egresar, en orden: nota inicial, notas de evolución, reporte y, al final, la defunción.</summary>
public sealed record PaqueteExpediente(
    IReadOnlyList<DocumentoClinicoExpediente> Documentos,
    FallecimientoExpediente? Fallecimiento)
{
    public string FolioReporte => Documentos[^1].FolioReferencia;
}

/// <summary>
/// Arma los documentos de Expediente a partir del ingreso (CU29), con los folios que pidió Expediente:
/// {folio}-NI nota inicial, {folio}-EV01.. notas de evolución, {folio}-REP reporte y {folio}-DEF defunción.
/// Cada nota va firmada por su autor; el reporte no repite el texto de las notas, solo sus folios.
/// </summary>
public static class PaqueteExpedienteMapeo
{
    public const string TipoNotaMedica = "NOTA_MEDICA";
    public const string TipoReporte = "REPORTE_ATENCION_URGENCIAS";
    public const string NotaConsulta = "CONSULTA";
    public const string NotaEvolucion = "EVOLUCION";

    public static string FolioNotaInicial(string folio) => $"{folio}-NI";
    public static string FolioEvolucion(string folio, int numero) => $"{folio}-EV{numero:00}";
    public static string FolioReporte(string folio) => $"{folio}-REP";
    public static string FolioDefuncion(string folio) => $"{folio}-DEF";

    public static PaqueteExpediente Construir(IngresoUrgencias ingreso)
    {
        ArgumentNullException.ThrowIfNull(ingreso);
        var egreso = ingreso.Egreso
            ?? throw new InvalidOperationException("Los documentos para Expediente se arman al egresar al paciente.");

        // Expediente exige autorPersonalUuid en todo documento: si una nota no lo trae, firma el médico que egresa.
        var autorRespaldo = egreso.PersonalUuid ?? ingreso.Valoracion?.MedicoPersonalUuid;

        var documentos = new List<DocumentoClinicoExpediente>();
        string? folioNotaInicial = null;

        if (ingreso.NotaInicial is { } n)
        {
            folioNotaInicial = FolioNotaInicial(ingreso.Folio);
            documentos.Add(new DocumentoClinicoExpediente(
                folioNotaInicial,
                ingreso.PacienteUuid,
                TipoNotaMedica,
                NotaConsulta,
                n.PersonalUuid ?? autorRespaldo,
                n.FechaRegistroUtc,
                new
                {
                    tipoNota = NotaConsulta,
                    motivoAtencion = n.MotivoAtencion,
                    resumenInterrogatorio = n.ResumenInterrogatorio,
                    exploracionFisica = n.ExploracionFisica,
                    estadoMental = n.EstadoMental,
                    resultadosEstudios = n.ResultadosEstudios,
                    diagnosticos = Diagnosticos(n.Diagnosticos),
                    signosVitales = Signos(n.SignosVitales),
                    planTratamiento = n.PlanTratamiento,
                    pronostico = n.Pronostico
                }));
        }

        var foliosEvolucion = new List<string>();
        var numero = 0;
        foreach (var e in ingreso.NotasEvolucion.OrderBy(e => e.FechaRegistroUtc))
        {
            var folioEv = FolioEvolucion(ingreso.Folio, ++numero);
            foliosEvolucion.Add(folioEv);
            documentos.Add(new DocumentoClinicoExpediente(
                folioEv,
                ingreso.PacienteUuid,
                TipoNotaMedica,
                NotaEvolucion,
                e.PersonalUuid ?? autorRespaldo,
                e.FechaRegistroUtc,
                new
                {
                    tipoNota = NotaEvolucion,
                    evolucion = e.Evolucion,
                    resultadosEstudios = e.ResultadosEstudios,
                    diagnosticos = Diagnosticos(e.Diagnosticos),
                    signosVitales = Signos(e.SignosVitales),
                    planTratamiento = e.PlanTratamiento,
                    pronostico = e.Pronostico
                }));
        }

        documentos.Add(new DocumentoClinicoExpediente(
            FolioReporte(ingreso.Folio),
            ingreso.PacienteUuid,
            TipoReporte,
            null,
            autorRespaldo,
            egreso.FechaEgresoUtc,
            new
            {
                fechaIngreso = HoraMexico.Formatear(ingreso.HoraLlegadaUtc),
                motivoConsulta = ingreso.MotivoConsulta,
                prioridadTriage = ingreso.PrioridadActual?.ToString().ToUpperInvariant(),
                tipoEgreso = ReporteAtencionMapeo.Codigo(egreso.Tipo.ToString()),
                diagnosticos = Diagnosticos(ingreso.Diagnosticos),
                signosVitales = Signos(ingreso.SignosVitales.MaxBy(s => s.FechaRegistroUtc)),
                procedimientos = ingreso.Procedimientos
                    .OrderBy(p => p.FechaRegistroUtc)
                    .Select(p => new
                    {
                        tipo = ReporteAtencionMapeo.Codigo(p.Tipo.ToString()),
                        descripcion = p.Descripcion,
                        fecha = HoraMexico.Formatear(p.FechaRegistroUtc)
                    })
                    .ToList(),
                indicacionesEgreso = egreso.IndicacionesEgreso,
                unidadDestino = egreso.UnidadDestino,
                folioDestino = egreso.FolioDestino,
                folioNotaInicial,
                foliosNotasEvolucion = foliosEvolucion
            }));

        var fallecimiento = egreso.Defuncion is { } d
            ? new FallecimientoExpediente(
                FolioDefuncion(ingreso.Folio),
                ingreso.PacienteUuid,
                d.FechaHoraDefuncionUtc,
                d.CausaDirectaCie10,
                d.CausaDirectaDescripcion,
                egreso.PersonalUuid,
                d.Observaciones)
            : null;

        return new PaqueteExpediente(documentos, fallecimiento);
    }

    private static object Diagnosticos(IEnumerable<RegistroDiagnostico> registros) =>
        EnviarSolicitudPisoHandler.ConvertirDiagnosticos(registros)
            .Select(d => new { codigoCie10 = d.CodigoCie10, descripcion = d.Descripcion, tipo = d.Tipo, certeza = d.Certeza })
            .ToList();

    /// <summary>Signos con los nombres que Expediente guarda tal cual. Sin peso ni talla (Urgencias no los mide).</summary>
    private static object? Signos(RegistroSignosVitales? s) => s is null
        ? null
        : new
        {
            presionSistolica = s.PresionSistolicaMmHg,
            presionDiastolica = s.PresionDiastolicaMmHg,
            frecuenciaCardiaca = s.FrecuenciaCardiacaLpm,
            frecuenciaRespiratoria = s.FrecuenciaRespiratoriaRpm,
            temperatura = s.TemperaturaCelsius,
            saturacionOxigeno = s.SaturacionOxigenoPorcentaje,
            glucosa = s.GlucosaMgDl,
            escalaGlasgow = s.EscalaGlasgow,
            escalaDolor = s.EscalaDolorEva,
            fechaToma = HoraMexico.Formatear(s.FechaRegistroUtc)
        };
}
