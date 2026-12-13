using MediatR;
using Urgencias.Application.CasosUso.Atencion.RegistrarNotaEvolucion;
using Urgencias.Application.CasosUso.Imagenologia.ConsultarEstudioImagen;
using Urgencias.Application.CasosUso.Imagenologia.SolicitarEstudioImagen;
using Urgencias.Application.CasosUso.Valoracion.RegistrarNotaInicial;
using Urgencias.Application.Comun;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.Front;

/// <summary>
/// Tanda de Valoración (Persona B): Notas e Imagenología con cada uno de sus estados, y los casos que faltaban
/// en Atender, Medicamentos y Consentimiento (pantallas sin folio y datos que se conservan tras un error).
/// </summary>
public sealed partial class VistasFrontRenderTests
{
    private static readonly DateTime FechaEstudioImagen = new(2026, 12, 13, 9, 30, 0, DateTimeKind.Unspecified);

    private static void AgregarRespuestasValoracion(ISender sender)
    {
        // Notas médicas
        Responder<RegistrarNotaInicialCommand, RegistrarNotaInicialResponse>(sender, c => c.Folio switch
        {
            "URG-NOTA-SV" => Resultado<RegistrarNotaInicialResponse>.Ok(new RegistrarNotaInicialResponse(
                Guid.NewGuid(), c.Folio, "Dolor torácico", ["I21.9", "I10"], true, DateTimeOffset.UtcNow)),
            "URG-NOTA-SIMPLE" => Resultado<RegistrarNotaInicialResponse>.Ok(new RegistrarNotaInicialResponse(
                Guid.NewGuid(), c.Folio, "Fiebre", [], false, DateTimeOffset.UtcNow)),
            _ => FolioInexistente<RegistrarNotaInicialResponse>()
        });

        Responder<RegistrarNotaEvolucionCommand, RegistrarNotaEvolucionResponse>(sender, c => c.Folio switch
        {
            "URG-NOTA-SV" => Resultado<RegistrarNotaEvolucionResponse>.Ok(new RegistrarNotaEvolucionResponse(
                Guid.NewGuid(), c.Folio, 3, ["I21.9"], true, DateTimeOffset.UtcNow)),
            "URG-NOTA-SIMPLE" => Resultado<RegistrarNotaEvolucionResponse>.Ok(new RegistrarNotaEvolucionResponse(
                Guid.NewGuid(), c.Folio, 1, [], false, DateTimeOffset.UtcNow)),
            _ => FolioInexistente<RegistrarNotaEvolucionResponse>()
        });

        // Imagenología
        Responder<SolicitarEstudioImagenCommand, SolicitarEstudioImagenResponse>(sender, c => c.Folio switch
        {
            "URG-IMG-PEND" => Resultado<SolicitarEstudioImagenResponse>.Ok(new SolicitarEstudioImagenResponse(
                c.Folio, Guid.NewGuid(), null, "ULTRASONIDO", "NORMAL", "PENDIENTE_ENVIO", true)),
            "URG-IMG-OK" => Resultado<SolicitarEstudioImagenResponse>.Ok(new SolicitarEstudioImagenResponse(
                c.Folio, Guid.NewGuid(), "IMG-2026-000123", "ULTRASONIDO", "NORMAL", "SOLICITADA", false)),
            _ => FolioInexistente<SolicitarEstudioImagenResponse>()
        });

        Responder<ConsultarEstudioImagenQuery, EstadoEstudioImagenDto>(sender, q => q.FolioSolicitud switch
        {
            "IMG-INFORMADA" => Resultado<EstadoEstudioImagenDto>.Ok(new EstadoEstudioImagenDto(
                q.FolioSolicitud, "TORAX_PA", "INFORMADA", FechaEstudioImagen, null,
                new RealizacionEstudioDto("ACC-9", null, null, FechaEstudioImagen),
                new InformeRadiologicoDto("Silueta cardiaca normal", "Sin alteraciones agudas", FechaEstudioImagen, null, true))),
            "IMG-CANCELADA" => Resultado<EstadoEstudioImagenDto>.Ok(new EstadoEstudioImagenDto(
                q.FolioSolicitud, "US_ABDOMEN", "CANCELADA", FechaEstudioImagen, "Paciente trasladado a otra unidad", null, null)),
            _ => Resultado<EstadoEstudioImagenDto>.Fallo("ESTUDIO_NO_ENCONTRADO", "Imagenología no encontró el estudio.")
        });
    }

    // ------------------------------------------------------------------
    // Pantallas sin folio
    // ------------------------------------------------------------------

    [Fact]
    public async Task Valoracion_NotasYAtenderSinFolio_NoMuestranLosAtajosDelFolio()
    {
        var client = await ClienteConSesion(RolesUrgencias.Medico);

        var notas = await Html(client, "/Valoracion/Notas");
        Assert.Contains("Nota inicial", notas);
        Assert.DoesNotContain("Ver historial", notas);

        var atender = await Html(client, "/Valoracion/Atender");
        Assert.Contains("Iniciar valoración", atender);
        Assert.DoesNotContain("Estabilización y procedimientos", atender);
    }

    [Theory]
    [InlineData("/Valoracion/Medicamentos", "Prescripción de medicamentos")]
    [InlineData("/Valoracion/Consentimiento", "Carta de consentimiento informado")]
    [InlineData("/Valoracion/Imagenologia", "Solicitar estudio")]
    [InlineData("/Valoracion/Sangre", "Sangre de estabilización")]
    public async Task Valoracion_PantallaSinFolio_SePinta(string url, string titulo)
    {
        var html = await Html(await ClienteConSesion(RolesUrgencias.Medico), url);

        Assert.Contains(titulo, html);
    }

    // ------------------------------------------------------------------
    // Notas médicas
    // ------------------------------------------------------------------

    [Theory]
    [InlineData("URG-NOTA-SV", "Nota inicial registrada con 2 diagnóstico(s) y los últimos signos vitales.")]
    [InlineData("URG-NOTA-SIMPLE", "Nota inicial registrada con 0 diagnóstico(s).")]
    [InlineData("URG-NOTA-X", "No existe el folio solicitado.")]
    public async Task Valoracion_Notas_Inicial_PintaCadaResultado(string folio, string texto)
    {
        var client = await ClienteConSesion(RolesUrgencias.Medico);

        var html = await Enviar(client, $"/Valoracion/Notas?folio={folio}", "/Valoracion/Notas?handler=Inicial",
            new Dictionary<string, string>
            {
                ["Folio"] = folio,
                ["Inicial.ResumenInterrogatorio"] = "Dolor de dos horas",
                ["Inicial.ExploracionFisica"] = "Diaforético",
                ["Inicial.PlanTratamiento"] = "Monitoreo continuo",
                ["Inicial.Pronostico"] = "Reservado"
            });

        Assert.Contains(texto, html);
    }

    [Theory]
    [InlineData("URG-NOTA-SV", "Nota de evolución #3 registrada con los últimos signos vitales.")]
    [InlineData("URG-NOTA-SIMPLE", "Nota de evolución #1 registrada.")]
    [InlineData("URG-NOTA-X", "No existe el folio solicitado.")]
    public async Task Valoracion_Notas_Evolucion_PintaCadaResultado(string folio, string texto)
    {
        var client = await ClienteConSesion(RolesUrgencias.Medico);

        var html = await Enviar(client, $"/Valoracion/Notas?folio={folio}", "/Valoracion/Notas?handler=Evolucion",
            new Dictionary<string, string>
            {
                ["Folio"] = folio,
                ["Evolucion.Evolucion"] = "Mejoría del dolor",
                ["Evolucion.PlanTratamiento"] = "Continuar manejo",
                ["Evolucion.Pronostico"] = "Bueno"
            });

        Assert.Contains(texto, html);
    }

    // ------------------------------------------------------------------
    // Imagenología
    // ------------------------------------------------------------------

    [Theory]
    [InlineData("URG-IMG-PEND", "Imagenología no respondió.", "alert alert-warning")]
    [InlineData("URG-IMG-OK", "ULTRASONIDO (NORMAL) · SOLICITADA", "IMG-2026-000123")]
    [InlineData("URG-IMG-X", "No existe el folio solicitado.", "alert alert-danger")]
    public async Task Valoracion_Imagenologia_Solicitar_PintaPendienteEnviadaYError(string folio, string texto, string otroTexto)
    {
        var client = await ClienteConSesion(RolesUrgencias.Medico);

        var html = await Enviar(client, $"/Valoracion/Imagenologia?folio={folio}", "/Valoracion/Imagenologia?handler=Solicitar",
            new Dictionary<string, string>
            {
                ["Folio"] = folio,
                ["Estudio"] = nameof(TipoEstudioImagen.Ultrasonido),
                ["Prioridad"] = nameof(PrioridadEstudioImagen.Normal),
                ["Indicaciones"] = "Dolor en hipocondrio derecho"
            });

        Assert.Contains(texto, html);
        Assert.Contains(otroTexto, html);
    }

    [Theory]
    [InlineData("IMG-INFORMADA", "Sin alteraciones agudas", "text-bg-success")]
    [InlineData("IMG-CANCELADA", "Paciente trasladado a otra unidad", "Sin informe todavía")]
    [InlineData("IMG-NO-EXISTE", "Imagenología no encontró el estudio.", "alert alert-danger")]
    public async Task Valoracion_Imagenologia_Estado_PintaInformeCancelacionYError(string folioEstudio, string texto, string otroTexto)
    {
        var html = await Html(await ClienteConSesion(RolesUrgencias.Medico),
            $"/Valoracion/Imagenologia?folio=URG-1&folioEstudio={folioEstudio}");

        Assert.Contains(texto, html);
        Assert.Contains(otroTexto, html);
    }

    // ------------------------------------------------------------------
    // Consentimiento y Medicamentos: lo capturado se conserva
    // ------------------------------------------------------------------

    [Fact]
    public async Task Valoracion_Consentimiento_ConError_ConservaLoCapturadoYMarcaElProcedimiento()
    {
        var client = await ClienteConSesion(RolesUrgencias.Medico);

        var html = await Enviar(client, "/Valoracion/Consentimiento?folio=URG-CONS-FAM", "/Valoracion/Consentimiento",
            new Dictionary<string, string>
            {
                ["Folio"] = "URG-CONS-FAM",
                ["Datos.ClaveProcedimiento"] = "PRC-001",
                ["Datos.ActoAutorizado"] = "Apendicectomía abierta",
                ["Datos.RiesgosYBeneficios"] = "Sangrado e infección",
                ["Datos.AutorizaContingencias"] = "true",
                ["Datos.Otorgante"] = nameof(OtorganteConsentimiento.Familiar),
                ["Datos.NombreOtorgante"] = "Ana López",
                ["Datos.Parentesco"] = "Hija",
                ["Datos.MotivoNoFirmaPaciente"] = "Paciente inconsciente",
                ["Datos.Testigo1"] = "Testigo Uno",
                ["Datos.Testigo2"] = "Testigo Dos",
                ["Datos.Aceptado"] = "false",
                ["Datos.FirmadoEnPapel"] = "true"
            });

        Assert.Contains("No existe el folio solicitado.", html);
        Assert.Contains("PRC-001 · Apendicectomía", html);
        Assert.Matches("<option(?=[^>]*value=\"PRC-001\")(?=[^>]*selected=\"selected\")[^>]*>", html);
        Assert.Contains("value=\"Hija\"", html);
    }

    [Fact]
    public async Task Valoracion_Medicamentos_RecetaPendienteConConfirmacion_MantieneLaJustificacion()
    {
        var client = await ClienteConSesion(RolesUrgencias.Medico);

        var html = await Enviar(client, "/Valoracion/Medicamentos?folio=URG-REC-PENDIENTE", "/Valoracion/Medicamentos?handler=Prescribir",
            new Dictionary<string, string>
            {
                ["Folio"] = "URG-REC-PENDIENTE",
                ["Partidas[0].Clave"] = "SIM-MED-002",
                ["Partidas[0].Dosis"] = "30 mg",
                ["Partidas[0].Via"] = nameof(ViaAdministracion.Intramuscular),
                ["Partidas[0].Frecuencia"] = "cada 8 horas",
                ["Partidas[0].Cantidad"] = "2",
                ["Indicaciones"] = "Vigilar dolor",
                ["ConfirmarPeseAAlergia"] = "true",
                ["JustificacionAlergia"] = "Beneficio clínico mayor al riesgo"
            });

        Assert.Contains("Reintentar envío a Farmacia", html);
        Assert.Contains("Justificación clínica", html);
        Assert.Contains("Beneficio clínico mayor al riesgo", html);
        Assert.Contains("value=\"30 mg\"", html);
    }
}
