using MediatR;
using Urgencias.Application.CasosUso.Medicamentos.PrescribirMedicamento;
using Urgencias.Application.CasosUso.Medicamentos.ValidarAlergias;
using Urgencias.Application.CasosUso.Procedimientos.RegistrarConsentimientoInformado;
using Urgencias.Application.CasosUso.Sangre.ConsultarDisponibilidadSangre;
using Urgencias.Application.CasosUso.Sangre.SolicitarSangreEstabilizacion;
using Urgencias.Application.CasosUso.Valoracion.BuscarDiagnosticosCie10;
using Urgencias.Application.CasosUso.Valoracion.IniciarValoracionMedica;
using Urgencias.Application.CasosUso.Valoracion.RegistrarDiagnostico;
using Urgencias.Application.Comun;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.Front;

/// <summary>
/// Quinta tanda: renderizado POST/GET de las vistas Razor de Valoración
/// (Medicamentos, Atender, Consentimiento y Sangre) para cubrir sus ramas @if.
/// </summary>
public sealed partial class VistasFrontRenderTests
{
    private static void AgregarRespuestasTanda5(ISender sender)
    {
        // Medicamentos (CU18 / CU19)
        Responder<ValidarAlergiasQuery, ValidarAlergiasResponse>(sender, q => q.Folio switch
        {
            "URG-ALERG-ROJA" => Resultado<ValidarAlergiasResponse>.Ok(new ValidarAlergiasResponse(
                q.Folio, q.Medicamento, true, ["Penicilina", "Látex"], ["Penicilina"], null)),
            "URG-ALERG-SINVERIF" => Resultado<ValidarAlergiasResponse>.Ok(new ValidarAlergiasResponse(
                q.Folio, q.Medicamento, false, [], [], "Expediente no respondió; verificar verbalmente.")),
            _ => Resultado<ValidarAlergiasResponse>.Ok(new ValidarAlergiasResponse(
                q.Folio, q.Medicamento, true, [], [], null))
        });

        Responder<PrescribirMedicamentoCommand, PrescribirMedicamentoResponse>(sender, c => c.Folio switch
        {
            "URG-REC-ALERGIA" => Resultado<PrescribirMedicamentoResponse>.Fallo("ALERGIA_DETECTADA", "Alergia a penicilina detectada."),
            "URG-REC-PENDIENTE" => Resultado<PrescribirMedicamentoResponse>.Ok(new PrescribirMedicamentoResponse(
                Guid.NewGuid(), c.Folio, null, "PENDIENTE_ENVIO", true,
                [new PartidaRecetaDto("SIM-MED-001", "Paracetamol 500 mg", "500 mg", ViaAdministracion.Oral, "cada 8h", 3, null)],
                true, [], ["Se conservará el borrador para reintento."])),
            _ => Resultado<PrescribirMedicamentoResponse>.Ok(new PrescribirMedicamentoResponse(
                Guid.NewGuid(), c.Folio, "FAR-2026-001", "LISTA_PARA_RECOGER", false,
                [new PartidaRecetaDto("SIM-MED-001", "Paracetamol 500 mg", "500 mg", ViaAdministracion.Oral, "cada 8h", 3, 3)],
                true, [], []))
        });

        // Atender (CU11 / CU13)
        Responder<BuscarDiagnosticosCie10Query, IReadOnlyList<DiagnosticoCie10Dto>>(sender, q =>
            Resultado<IReadOnlyList<DiagnosticoCie10Dto>>.Ok(
                q.Texto == "nada" ? [] : [new DiagnosticoCie10Dto("I21.9", "Infarto agudo del miocardio")]));

        Responder<IniciarValoracionMedicaCommand, IniciarValoracionMedicaResponse>(sender, c => c.Folio switch
        {
            "URG-VAL-COMPLETA" => Resultado<IniciarValoracionMedicaResponse>.Ok(new IniciarValoracionMedicaResponse(
                c.Folio, EstadoIngresoUrgencias.EnAtencion, "Dra. Valoración", DateTimeOffset.UtcNow, true,
                ["Penicilina"], ["Hipertensión"], GrupoSanguineo.O, FactorRh.Positivo)),
            "URG-VAL-MINIMA" => Resultado<IniciarValoracionMedicaResponse>.Ok(new IniciarValoracionMedicaResponse(
                c.Folio, EstadoIngresoUrgencias.EnAtencion, "Dra. Valoración", DateTimeOffset.UtcNow, false,
                [], [], null, null)),
            "URG-VAL-YA" => Resultado<IniciarValoracionMedicaResponse>.Fallo("VALORACION_YA_INICIADA", "La valoración ya había iniciado."),
            _ => FolioInexistente<IniciarValoracionMedicaResponse>()
        });

        Responder<RegistrarDiagnosticoCommand, RegistrarDiagnosticoResponse>(sender, c =>
            Resultado<RegistrarDiagnosticoResponse>.Ok(new RegistrarDiagnosticoResponse(
                Guid.NewGuid(), c.Folio, c.CodigoCie10, "Infarto agudo del miocardio", c.Tipo, c.Certeza, DateTimeOffset.UtcNow)));

        // Consentimiento (CU16)
        Responder<RegistrarConsentimientoInformadoCommand, RegistrarConsentimientoInformadoResponse>(sender, c => c.Folio switch
        {
            "URG-CONS-OK" => Resultado<RegistrarConsentimientoInformadoResponse>.Ok(new RegistrarConsentimientoInformadoResponse(
                Guid.NewGuid(), c.Folio, c.ClaveProcedimiento, c.Otorgante, true, DateTimeOffset.UtcNow, "Carta archivada.")),
            "URG-CONS-NO" => Resultado<RegistrarConsentimientoInformadoResponse>.Ok(new RegistrarConsentimientoInformadoResponse(
                Guid.NewGuid(), c.Folio, c.ClaveProcedimiento, c.Otorgante, false, DateTimeOffset.UtcNow, null)),
            _ => FolioInexistente<RegistrarConsentimientoInformadoResponse>()
        });

        // Sangre (CU15)
        Responder<ConsultarDisponibilidadSangreQuery, DisponibilidadSangreResponse>(sender, q =>
            Resultado<DisponibilidadSangreResponse>.Ok(q.Folio == "URG-SAN-SI"
                ? new DisponibilidadSangreResponse(q.Folio, "Eritrocitos", GrupoSanguineo.O, FactorRh.Positivo, true)
                : new DisponibilidadSangreResponse(q.Folio, "Plaquetas", null, null, false)));

        Responder<SolicitarSangreEstabilizacionCommand, SolicitudSangreResponse>(sender, c => c.Folio switch
        {
            "URG-SAN-PEND" => Resultado<SolicitudSangreResponse>.Ok(new SolicitudSangreResponse(
                c.Folio, Guid.NewGuid(), null, "Eritrocitos", 2, 0, 2, "PENDIENTE_ENVIO", true, ["Se reenviará automáticamente."])),
            "URG-SAN-OK" => Resultado<SolicitudSangreResponse>.Ok(new SolicitudSangreResponse(
                c.Folio, Guid.NewGuid(), "BS-2026-01", "Eritrocitos", 2, 1, 1, "RESERVADA", false, [])),
            _ => FolioInexistente<SolicitudSangreResponse>()
        });
    }

    [Fact]
    public async Task Valoracion_Medicamentos_RenderizaAlergiasRecetaPendienteEnviadaYConfirmacion()
    {
        var client = await ClienteConSesion(RolesUrgencias.Medico);

        var htmlSinClave = await Enviar(client, "/Valoracion/Medicamentos?folio=URG-1", "/Valoracion/Medicamentos?handler=Alergias",
            new Dictionary<string, string> { ["Folio"] = "URG-1" });
        Assert.Contains("Elige al menos un medicamento", htmlSinClave);

        var htmlRoja = await Enviar(client, "/Valoracion/Medicamentos?folio=URG-ALERG-ROJA", "/Valoracion/Medicamentos?handler=Alergias",
            new Dictionary<string, string> { ["Folio"] = "URG-ALERG-ROJA", ["Partidas[0].Clave"] = "SIM-MED-006" });
        Assert.Contains("posible alergia", htmlRoja);
        Assert.Contains("Látex", htmlRoja);

        var htmlSinVerif = await Enviar(client, "/Valoracion/Medicamentos?folio=URG-ALERG-SINVERIF", "/Valoracion/Medicamentos?handler=Alergias",
            new Dictionary<string, string> { ["Folio"] = "URG-ALERG-SINVERIF", ["Partidas[0].Clave"] = "SIM-MED-001" });
        Assert.Contains("ninguna registrada", htmlSinVerif);
        Assert.Contains("Expediente no respondió", htmlSinVerif);

        var htmlOkAlerg = await Enviar(client, "/Valoracion/Medicamentos?folio=URG-ALERG-OK", "/Valoracion/Medicamentos?handler=Alergias",
            new Dictionary<string, string> { ["Folio"] = "URG-ALERG-OK", ["Partidas[0].Clave"] = "SIM-MED-001" });
        Assert.Contains("sin coincidencias", htmlOkAlerg);

        var htmlConfirmar = await Enviar(client, "/Valoracion/Medicamentos?folio=URG-REC-ALERGIA", "/Valoracion/Medicamentos?handler=Prescribir",
            new Dictionary<string, string> { ["Folio"] = "URG-REC-ALERGIA", ["Partidas[0].Clave"] = "SIM-MED-006" });
        Assert.Contains("Prescribir de todos modos", htmlConfirmar);

        var htmlPend = await Enviar(client, "/Valoracion/Medicamentos?folio=URG-REC-PENDIENTE", "/Valoracion/Medicamentos?handler=Prescribir",
            new Dictionary<string, string> { ["Folio"] = "URG-REC-PENDIENTE", ["Partidas[0].Clave"] = "SIM-MED-001" });
        Assert.Contains("Reintentar envío a Farmacia", htmlPend);

        var htmlEnv = await Enviar(client, "/Valoracion/Medicamentos?folio=URG-REC-OK", "/Valoracion/Medicamentos?handler=Prescribir",
            new Dictionary<string, string> { ["Folio"] = "URG-REC-OK", ["Partidas[0].Clave"] = "SIM-MED-001" });
        Assert.Contains("FAR-2026-001", htmlEnv);
        Assert.Contains("surtidas 3", htmlEnv);
    }

    [Fact]
    public async Task Valoracion_Atender_RenderizaBusquedaValoracionCompletaMinimaAvisoYDiagnostico()
    {
        var client = await ClienteConSesion(RolesUrgencias.Medico);

        var htmlResultados = await Html(client, "/Valoracion/Atender?folio=URG-1&buscar=infarto");
        Assert.Contains("I21.9", htmlResultados);
        Assert.Contains("Notas médicas", htmlResultados);

        var htmlSinResultados = await Html(client, "/Valoracion/Atender?folio=URG-1&buscar=nada");
        Assert.Contains("Sin resultados", htmlSinResultados);

        var htmlCompleta = await Enviar(client, "/Valoracion/Atender?folio=URG-VAL-COMPLETA", "/Valoracion/Atender?handler=Iniciar",
            new Dictionary<string, string> { ["Folio"] = "URG-VAL-COMPLETA" });
        Assert.Contains("Hipertensión", htmlCompleta);
        Assert.Contains("O Positivo", htmlCompleta);

        var htmlMinima = await Enviar(client, "/Valoracion/Atender?folio=URG-VAL-MINIMA", "/Valoracion/Atender?handler=Iniciar",
            new Dictionary<string, string> { ["Folio"] = "URG-VAL-MINIMA" });
        Assert.Contains("Sin alergias registradas", htmlMinima);
        Assert.Contains("Expediente Clínico no respondió", htmlMinima);

        var htmlAviso = await Enviar(client, "/Valoracion/Atender?folio=URG-VAL-YA", "/Valoracion/Atender?handler=Iniciar",
            new Dictionary<string, string> { ["Folio"] = "URG-VAL-YA" });
        Assert.Contains("La valoración ya había iniciado.", htmlAviso);

        var htmlError = await Enviar(client, "/Valoracion/Atender?folio=URG-NO", "/Valoracion/Atender?handler=Iniciar",
            new Dictionary<string, string> { ["Folio"] = "URG-NO" });
        Assert.Contains("No existe el folio solicitado.", htmlError);

        var htmlDiag = await Enviar(client, "/Valoracion/Atender?folio=URG-VAL-COMPLETA", "/Valoracion/Atender?handler=Diagnostico",
            new Dictionary<string, string> { ["Folio"] = "URG-VAL-COMPLETA", ["Codigo"] = "I21.9" });
        Assert.Contains("Registrado:", htmlDiag);
    }

    [Fact]
    public async Task Valoracion_ConsentimientoYSangre_RenderizanTodosLosEstados()
    {
        var client = await ClienteConSesion(RolesUrgencias.Medico);

        // Consentimiento con catálogo y sin catálogo + aceptado / no aceptado / error
        var htmlConsOk = await Enviar(client, "/Valoracion/Consentimiento?folio=URG-CONS-OK", "/Valoracion/Consentimiento",
            new Dictionary<string, string> { ["Folio"] = "URG-CONS-OK", ["Datos.ClaveProcedimiento"] = "PRC-001", ["Datos.Aceptado"] = "true" });
        Assert.Contains("ACEPTADO", htmlConsOk);
        Assert.Contains("Carta archivada.", htmlConsOk);

        await ConModulo(e => _quirofanoCatalogo = e, 2, async () =>
        {
            var htmlConsNo = await Enviar(client, "/Valoracion/Consentimiento?folio=URG-CONS-NO", "/Valoracion/Consentimiento",
                new Dictionary<string, string> { ["Folio"] = "URG-CONS-NO", ["Datos.ClaveProcedimiento"] = "PRC-001", ["Datos.Aceptado"] = "false" });
            Assert.Contains("NO ACEPTADO", htmlConsNo);
            Assert.Contains("placeholder=\"PRC-001\"", htmlConsNo);
        });

        var htmlConsErr = await Enviar(client, "/Valoracion/Consentimiento?folio=URG-ERR", "/Valoracion/Consentimiento",
            new Dictionary<string, string> { ["Folio"] = "URG-ERR" });
        Assert.Contains("No existe el folio solicitado.", htmlConsErr);

        // Sangre: disponibilidad con/sin grupo, solicitud pendiente/enviada/error
        var htmlDispSi = await Enviar(client, "/Valoracion/Sangre?folio=URG-SAN-SI", "/Valoracion/Sangre?handler=Disponibilidad",
            new Dictionary<string, string> { ["Folio"] = "URG-SAN-SI" });
        Assert.Contains("disponible", htmlDispSi);
        Assert.Contains("O Positivo", htmlDispSi);

        var htmlDispNo = await Enviar(client, "/Valoracion/Sangre?folio=URG-SAN-NO", "/Valoracion/Sangre?handler=Disponibilidad",
            new Dictionary<string, string> { ["Folio"] = "URG-SAN-NO" });
        Assert.Contains("sin disponibilidad", htmlDispNo);

        var htmlSanPend = await Enviar(client, "/Valoracion/Sangre?folio=URG-SAN-PEND", "/Valoracion/Sangre?handler=Solicitar",
            new Dictionary<string, string> { ["Folio"] = "URG-SAN-PEND" });
        Assert.Contains("Banco no respondió.", htmlSanPend);
        Assert.Contains("Se reenviará automáticamente.", htmlSanPend);

        var htmlSanOk = await Enviar(client, "/Valoracion/Sangre?folio=URG-SAN-OK", "/Valoracion/Sangre?handler=Solicitar",
            new Dictionary<string, string> { ["Folio"] = "URG-SAN-OK" });
        Assert.Contains("BS-2026-01", htmlSanOk);

        var htmlSanErr = await Enviar(client, "/Valoracion/Sangre?folio=URG-ERR", "/Valoracion/Sangre?handler=Solicitar",
            new Dictionary<string, string> { ["Folio"] = "URG-ERR" });
        Assert.Contains("No existe el folio solicitado.", htmlSanErr);
    }
}
