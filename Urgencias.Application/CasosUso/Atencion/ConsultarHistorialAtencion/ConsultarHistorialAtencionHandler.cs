using System.Globalization;
using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Atencion.ConsultarHistorialAtencion;

public sealed class ConsultarHistorialAtencionHandler
    : IRequestHandler<ConsultarHistorialAtencionQuery, Resultado<HistorialAtencionDto>>
{
    public const string EventoLlegada = "LLEGADA";
    public const string EventoSignos = "SIGNOS_VITALES";
    public const string EventoTriage = "TRIAGE";
    public const string EventoValoracion = "VALORACION";
    public const string EventoDiagnostico = "DIAGNOSTICO";
    public const string EventoNotaInicial = "NOTA_INICIAL";
    public const string EventoNotaEvolucion = "NOTA_EVOLUCION";
    public const string EventoManiobra = "MANIOBRA";
    public const string EventoProcedimiento = "PROCEDIMIENTO";
    public const string EventoSangre = "SANGRE";
    public const string EventoMedicamento = "MEDICAMENTO";
    public const string EventoTraslado = "TRASLADO";
    public const string EventoEgreso = "EGRESO";

    private readonly IIngresoUrgenciasRepositorio _ingresoRepositorio;

    public ConsultarHistorialAtencionHandler(IIngresoUrgenciasRepositorio ingresoRepositorio)
    {
        _ingresoRepositorio = ingresoRepositorio;
    }

    public async Task<Resultado<HistorialAtencionDto>> Handle(
        ConsultarHistorialAtencionQuery request,
        CancellationToken cancellationToken)
    {
        var folio = request.Folio.Trim();
        var ingreso = await _ingresoRepositorio.ObtenerPorFolioLecturaAsync(folio, cancellationToken);

        if (ingreso is null)
        {
            return Resultado<HistorialAtencionDto>.Fallo(
                "FOLIO_NO_ENCONTRADO",
                $"No se encontró un ingreso con el folio '{folio}'.");
        }

        return Resultado<HistorialAtencionDto>.Ok(new HistorialAtencionDto(
            ingreso.Folio,
            ingreso.PacienteUuid,
            ingreso.NombrePaciente,
            ingreso.EsNoIdentificado,
            ingreso.EdadPacienteAnios,
            ingreso.MotivoConsulta,
            ingreso.Estado,
            ingreso.PrioridadActual,
            ingreso.ConsultorioAsignadoNombre,
            ingreso.MedicoAsignadoNombre,
            ingreso.HoraLlegadaUtc,
            ArmarEventos(ingreso)));
    }

    /// <summary>Línea de tiempo del más antiguo al más reciente.</summary>
    public static IReadOnlyList<EventoHistorialDto> ArmarEventos(IngresoUrgencias ingreso)
    {
        var eventos = new List<EventoHistorialDto>
        {
            new(ingreso.HoraLlegadaUtc, EventoLlegada,
                ingreso.EsNoIdentificado ? "Llegada (paciente no identificado)" : "Llegada a urgencias",
                $"{ingreso.MotivoConsulta} · {ingreso.FormaLlegada}",
                ingreso.RegistradoPor)
        };

        eventos.AddRange(ingreso.SignosVitales.Select(s => new EventoHistorialDto(
            s.FechaRegistroUtc, EventoSignos, "Signos vitales", DescribirSignos(s), s.RegistradoPor)));

        eventos.AddRange(ingreso.HistorialTriage.Select(t => new EventoHistorialDto(
            t.FechaClasificacionUtc,
            EventoTriage,
            t.EsReclasificacion ? $"Reclasificación: {t.PrioridadAnterior} → {t.Prioridad}" : $"Triage: {t.Prioridad}",
            t.ActivoAlertaRoja ? $"ALERTA ROJA · {t.Justificacion}" : t.Justificacion,
            t.ClasificadoPor)));

        if (ingreso.Valoracion is { } v)
        {
            eventos.Add(new EventoHistorialDto(v.FechaInicioUtc, EventoValoracion, "Inicio de valoración médica",
                v.AntecedentesConsultados ? "Antecedentes consultados en Expediente Clínico" : "Expediente Clínico no respondió",
                v.MedicoNombre));
        }

        eventos.AddRange(ingreso.Diagnosticos.Select(d => new EventoHistorialDto(
            d.FechaRegistroUtc,
            EventoDiagnostico,
            $"Diagnóstico {d.CodigoCie10}",
            $"{d.DescripcionCie10} · {(d.Tipo == TipoDiagnostico.Principal ? "Principal" : "Secundario")}, " +
            $"{(d.Certeza == CertezaDiagnostico.Definitivo ? "definitivo" : "presuntivo")}",
            d.RegistradoPor)));

        if (ingreso.NotaInicial is { } n)
        {
            eventos.Add(new EventoHistorialDto(n.FechaRegistroUtc, EventoNotaInicial, "Nota inicial",
                $"Plan: {n.PlanTratamiento} · Pronóstico: {n.Pronostico}", n.MedicoNombre));
        }

        eventos.AddRange(ingreso.NotasEvolucion.Select(e => new EventoHistorialDto(
            e.FechaRegistroUtc, EventoNotaEvolucion, "Nota de evolución",
            $"{e.Evolucion} · Plan: {e.PlanTratamiento} · Pronóstico: {e.Pronostico}", e.MedicoNombre)));

        eventos.AddRange(ingreso.Maniobras.Select(m => new EventoHistorialDto(
            m.FechaRegistroUtc, EventoManiobra, $"Maniobra: {m.Tipo}",
            $"Resultado: {m.Resultado}{(m.CodigoActivado == CodigoActivado.Ninguno ? null : $" · Código {m.CodigoActivado}")}",
            m.RegistradoPor)));

        eventos.AddRange(ingreso.Procedimientos.Select(p => new EventoHistorialDto(
            p.FechaRegistroUtc, EventoProcedimiento,
            p.Tipo == TipoProcedimiento.Otro && !string.IsNullOrWhiteSpace(p.Descripcion) ? $"Procedimiento: {p.Descripcion}" : $"Procedimiento: {p.Tipo}",
            p.RegionAnatomica, p.RegistradoPor)));

        eventos.AddRange(ingreso.SolicitudesSangre.Select(s => new EventoHistorialDto(
            s.FechaSolicitudUtc, EventoSangre, $"Sangre: {s.Componente}",
            $"Solicitadas {s.Solicitadas}, entregadas {s.Entregadas}, pendientes {s.Pendientes} · {s.EstadoBanco}" +
            (s.FolioBancoSangre is null ? null : $" · {s.FolioBancoSangre}"),
            s.SolicitadoPor)));

        eventos.AddRange(ingreso.AdministracionesMedicamento.Select(a => new EventoHistorialDto(
            a.HoraAdministracionUtc,
            EventoMedicamento,
            $"Medicamento: {a.Medicamento}",
            DescribirAdministracion(a),
            a.RegistradoPor)));

        if (ingreso.TrasladoSolicitado is { } tr)
        {
            var titulo = tr.Destino == DepartamentoExterno.PisoHospitalario
                ? "Traslado a Piso Hospitalario"
                : "Solicitud de cirugía a Quirófano";
            var folioExterno = tr.FolioSolicitudExterna is null ? null : $" · {tr.FolioSolicitudExterna}";
            eventos.Add(new EventoHistorialDto(
                tr.FechaSolicitudUtc,
                EventoTraslado,
                titulo,
                $"{tr.Estado}{folioExterno}",
                tr.SolicitadoPor));
        }

        if (ingreso.Egreso is { } eg)
        {
            var detalle = eg.Defuncion is { } d
                ? $"Defunción · causa {d.CausaDirectaCie10} {d.CausaDirectaDescripcion}"
                : eg.IndicacionesEgreso ?? eg.FolioDestino ?? eg.UnidadDestino;
            eventos.Add(new EventoHistorialDto(
                eg.FechaEgresoUtc, EventoEgreso, $"Egreso: {eg.Tipo}",
                $"{detalle} · Reporte a Expediente: {eg.EstadoEnvioReporte}".TrimStart(' ', '·'),
                eg.MedicoNombre));
        }

        return eventos.OrderBy(e => e.FechaUtc).ToList();
    }

    private static string DescribirSignos(RegistroSignosVitales s)
    {
        var glucosa = s.GlucosaMgDl is { } g ? $" · Glucosa {g}" : string.Empty;

        return string.Create(
            CultureInfo.InvariantCulture,
            $"TA {s.PresionSistolicaMmHg}/{s.PresionDiastolicaMmHg} · FC {s.FrecuenciaCardiacaLpm} · FR {s.FrecuenciaRespiratoriaRpm} · T {s.TemperaturaCelsius:0.0} °C · SpO2 {s.SaturacionOxigenoPorcentaje}% · Glasgow {s.EscalaGlasgow} · EVA {s.EscalaDolorEva}{glucosa}");
    }

    private static string DescribirAdministracion(RegistroAdministracionMedicamento a)
    {
        var dosis = a.Dosis.ToString("0.##", CultureInfo.InvariantCulture);
        var clave = string.IsNullOrWhiteSpace(a.ClaveCuadroBasico) ? null : $" · Clave {a.ClaveCuadroBasico}";
        var obs = string.IsNullOrWhiteSpace(a.Observaciones) ? null : $" · {a.Observaciones}";
        return $"{dosis} {a.Unidad} · Vía {a.Via}{clave}{obs}";
    }
}
