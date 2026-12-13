using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Urgencias.Infrastructure.ModulosExternos.Http;
using Xunit;

namespace Urgencias.Tests.Infraestructura;

/// <summary>
/// Pruebas enfocadas en ramas de parseo, valores nulos y estados alternos en
/// ExpedienteReportesClienteHttp, PisoHospitalarioClienteHttp, ImagenologiaClienteHttp y FarmaciaClienteHttp.
/// </summary>
public sealed class ModulosExternosHttpBranchTests
{
    private sealed class RespuestaHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static (IHttpClientFactory Factory, IGestorTokenModuloExterno Gestor, ISolicitudExternaRepositorio Repo, IOptionsMonitor<OpcionesModulosExternos> Opciones)
        CrearInfra(DepartamentoExterno modulo, string baseUrl, HttpMessageHandler handler)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(handler, disposeHandler: false));

        var repo = Substitute.For<ISolicitudExternaRepositorio>();
        repo.ObtenerOCrearAntesDeEnviarAsync(Arg.Any<SolicitudExternaRegistro>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<SolicitudExternaRegistro>());

        var gestor = Substitute.For<IGestorTokenModuloExterno>();
        gestor.ObtenerTokenAsync(Arg.Any<DepartamentoExterno>(), Arg.Any<CancellationToken>()).Returns("tok-rama");

        var opciones = new OpcionesModulosExternos
        {
            Modulos =
            {
                [modulo.ToString()] = new OpcionesModuloExterno
                {
                    BaseUrl = baseUrl,
                    TimeoutSegundos = 5,
                    MaxReintentos = 0
                }
            }
        };
        var monitor = Substitute.For<IOptionsMonitor<OpcionesModulosExternos>>();
        monitor.CurrentValue.Returns(opciones);
        return (factory, gestor, repo, monitor);
    }

    // ---- ExpedienteReportesClienteHttp ----

    [Fact]
    public async Task ExpedienteReportes_CubreNulos201FallecimientoYError500()
    {
        var pacienteId = Guid.NewGuid();
        var handler = new RespuestaHandler(req =>
        {
            if (req.RequestUri!.AbsolutePath == ExpedienteReportesClienteHttp.RutaDocumentos)
            {
                return Json(HttpStatusCode.Created, "{}");
            }

            if (req.RequestUri!.AbsolutePath == ExpedienteReportesClienteHttp.RutaFallecimientos)
            {
                var body = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
                if (body.Contains("URG-FAL-OK", StringComparison.Ordinal))
                {
                    return Json(HttpStatusCode.Created, """{"data":{"attributes":{"folioDocumento":"FAL-01"}}}""");
                }

                if (body.Contains("URG-FAL-VACIO", StringComparison.Ordinal))
                {
                    return Json(HttpStatusCode.Created, """{"data":{}}""");
                }

                return Json(HttpStatusCode.InternalServerError, """{"errors":["Error interno"]}""");
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var (f, g, r, o) = CrearInfra(DepartamentoExterno.ExpedienteClinico, "http://exp:5104", handler);
        var cliente = new ExpedienteReportesClienteHttp(f, g, r, o, NullLogger<ExpedienteReportesClienteHttp>.Instance);

        var acuseDoc = await cliente.EnviarDocumentoClinicoAsync(new DocumentoClinicoExpediente(
            "URG-DOC-NULO", pacienteId, "REPORTE_ATENCION_URGENCIAS", null, null, DateTime.UtcNow, new { ok = true }));
        Assert.Null(acuseDoc.FolioDocumento);
        Assert.Equal("FIRMADO", acuseDoc.Estado);

        var acuseFalOk = await cliente.RegistrarFallecimientoAsync(new FallecimientoExpediente(
            "URG-FAL-OK", pacienteId, DateTime.UtcNow, "I21.9", "IAM", null, "Obs"));
        Assert.Equal("FAL-01", acuseFalOk.FolioDocumento);
        Assert.Equal("FIRMADO", acuseFalOk.Estado);

        var acuseFalVacio = await cliente.RegistrarFallecimientoAsync(new FallecimientoExpediente(
            "URG-FAL-VACIO", pacienteId, DateTime.UtcNow, "I21.9", "IAM", Guid.NewGuid(), null));
        Assert.Null(acuseFalVacio.FolioDocumento);
        Assert.Equal("FIRMADO", acuseFalVacio.Estado);

        await Assert.ThrowsAsync<ModuloExternoHttpException>(() => cliente.RegistrarFallecimientoAsync(
            new FallecimientoExpediente("URG-FAL-500", pacienteId, DateTime.UtcNow, "I21.9", "IAM", null, null)));

        Assert.Equal(
            ExpedienteReportesClienteHttp.UidDesdeFolio("URG-1"),
            ExpedienteReportesClienteHttp.UidDesdeFolio("URG-1"));
    }

    // ---- PisoHospitalarioClienteHttp ----

    [Fact]
    public void PisoHospitalario_DiagnosticoYContarCamas_CubreTodasLasRamasJson()
    {
        Assert.Null(PisoHospitalarioClienteHttp.DiagnosticoIngreso([]));

        var soloSec = PisoHospitalarioClienteHttp.DiagnosticoIngreso([new DiagnosticoContrato("J18.9", "Neumonía", "SECUNDARIO", "PRESUNTIVO")]);
        Assert.Equal("J18.9 Neumonía", soloSec);

        var largo = PisoHospitalarioClienteHttp.DiagnosticoIngreso([new DiagnosticoContrato("A00", new string('x', 300), "PRINCIPAL", "DEFINITIVO")]);
        Assert.Equal(250, largo!.Length);

        using var docAttrArray = JsonDocument.Parse("""{"data":{"attributes":[{"habitacion":101,"cama":"A","estado":"LIBRE"},{"habitacion":102,"cama":"B","estado":"OCUPADA"},"ignorar",{"attributes":{"habitacion":103,"cama":2,"estado":true}}]}}""");
        var d1 = PisoHospitalarioClienteHttp.ContarCamasLibres(docAttrArray.RootElement);
        Assert.Equal(2, d1.CamasLibres);

        using var docDataArray = JsonDocument.Parse("""{"data":[{"habitacion":"201","cama":"C"}]}""");
        Assert.Equal(1, PisoHospitalarioClienteHttp.ContarCamasLibres(docDataArray.RootElement).CamasLibres);

        using var docDirecto = JsonDocument.Parse("""[{"habitacion":"301","cama":"D"}]""");
        Assert.Equal(1, PisoHospitalarioClienteHttp.ContarCamasLibres(docDirecto.RootElement).CamasLibres);

        using var docInvalido = JsonDocument.Parse("""{"data":{"attributes":"no-lista"}}""");
        Assert.Equal(0, PisoHospitalarioClienteHttp.ContarCamasLibres(docInvalido.RootElement).CamasLibres);

        using var docSinData = JsonDocument.Parse("""{"otro":1}""");
        Assert.Equal(0, PisoHospitalarioClienteHttp.ContarCamasLibres(docSinData.RootElement).CamasLibres);
    }

    [Fact]
    public async Task PisoHospitalario_EnviarYConsultar_CubreEstadosCamaObjetoSoloHabitacionSoloCamaYNulos()
    {
        var handler = new RespuestaHandler(req =>
        {
            if (req.Method == HttpMethod.Post)
            {
                var body = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
                if (body.Contains("URG-SIN-ATTR", StringComparison.Ordinal))
                {
                    return Json(HttpStatusCode.OK, "{}");
                }

                if (body.Contains("URG-RECH", StringComparison.Ordinal))
                {
                    return Json(HttpStatusCode.OK, """{"data":{"attributes":{"estado":"RECHAZADA"}}}""");
                }

                if (body.Contains("URG-CANC", StringComparison.Ordinal))
                {
                    return Json(HttpStatusCode.OK, """{"data":{"attributes":{"folioReserva":"PH-C","estado":"CANCELADA"}}}""");
                }

                return Json(HttpStatusCode.OK, """{"data":{"attributes":{"folioReserva":"PH-A","estado":"PACIENTE_INGRESADO"}}}""");
            }

            return req.RequestUri!.AbsolutePath switch
            {
                "/api/reservas-cama/PH-404" => new HttpResponseMessage(HttpStatusCode.NotFound),
                "/api/reservas-cama/PH-SIN-CAMA" => Json(HttpStatusCode.OK, """{"data":{"attributes":{"habitacion":"   ","cama":true}}}"""),
                "/api/reservas-cama/PH-SOLO-HAB" => Json(HttpStatusCode.OK, """{"data":{"attributes":{"folioReserva":"PH-SOLO-HAB","estado":"ASIGNADA","habitacion":{"codigo":"H-10"}}}}"""),
                "/api/reservas-cama/PH-SOLO-CAMA" => Json(HttpStatusCode.OK, """{"data":{"attributes":{"folioReserva":"PH-SOLO-CAMA","estado":"ASIGNADA","cama":{"nombre":"C-2"}}}}"""),
                "/api/reservas-cama/PH-NUM" => Json(HttpStatusCode.OK, """{"data":{"attributes":{"folioReserva":"PH-NUM","estado":"ASIGNADA","habitacion":4,"cama":{"numero":9}}}}"""),
                _ => Json(HttpStatusCode.OK, """{"data":{}}""")
            };
        });

        var (f, g, r, o) = CrearInfra(DepartamentoExterno.PisoHospitalario, "http://piso:5103", handler);
        var cliente = new PisoHospitalarioClienteHttp(f, g, r, o, NullLogger<PisoHospitalarioClienteHttp>.Instance);

        SolicitudIngresoPiso Solicitud(string folio, ServicioDestinoPiso srv, bool urgente) => new(
            Guid.NewGuid(), folio, Guid.NewGuid(), Guid.NewGuid(), srv, [], urgente, "Motivo", null, null, []);

        await Assert.ThrowsAsync<HttpRequestException>(() => cliente.EnviarSolicitudIngresoAsync(Solicitud("URG-SIN-ATTR", ServicioDestinoPiso.TerapiaIntensiva, false)));
        var rRech = await cliente.EnviarSolicitudIngresoAsync(Solicitud("URG-RECH", ServicioDestinoPiso.Hospitalizacion, false));
        Assert.Equal(string.Empty, rRech.FolioSolicitud);
        var rCanc = await cliente.EnviarSolicitudIngresoAsync(Solicitud("URG-CANC", ServicioDestinoPiso.TerapiaIntensiva, true));
        Assert.Equal("CANCELADA", rCanc.Estado);
        var rIng = await cliente.EnviarSolicitudIngresoAsync(Solicitud("URG-ING", ServicioDestinoPiso.Hospitalizacion, true));
        Assert.Equal("PACIENTE_INGRESADO", rIng.Estado);

        Assert.Null(await cliente.ConsultarSolicitudAsync("PH-404"));
        Assert.Null(await cliente.ConsultarSolicitudAsync("PH-VACIO"));

        var sinCama = await cliente.ConsultarSolicitudAsync("PH-SIN-CAMA");
        Assert.Null(sinCama!.Cama);
        Assert.Equal("PH-SIN-CAMA", sinCama.FolioSolicitud);
        Assert.Equal(string.Empty, sinCama.Estado);

        var soloHab = await cliente.ConsultarSolicitudAsync("PH-SOLO-HAB");
        Assert.Equal("Habitación H-10", soloHab!.Cama!.ClaveCama);

        var soloCama = await cliente.ConsultarSolicitudAsync("PH-SOLO-CAMA");
        Assert.Equal("Cama C-2", soloCama!.Cama!.ClaveCama);

        var num = await cliente.ConsultarSolicitudAsync("PH-NUM");
        Assert.Equal("Habitación 4 · Cama 9", num!.Cama!.ClaveCama);
    }

    // ---- ImagenologiaClienteHttp ----

    [Fact]
    public async Task Imagenologia_CubreCatalogoNulosEstadosYConsultaConYSinInforme()
    {
        var handler = new RespuestaHandler(req =>
        {
            if (req.RequestUri!.AbsolutePath == "/api/catalogo/estudios")
            {
                return Json(HttpStatusCode.OK, """{"data":[{"attributes":{"codigo":"RX","nombre":null,"requiereContraste":null}},{"attributes":{"codigo":" "}},{"attributes":null}]}""");
            }

            if (req.Method == HttpMethod.Post)
            {
                var body = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
                if (body.Contains("URG-IMG-NULO", StringComparison.Ordinal))
                {
                    return Json(HttpStatusCode.OK, "{}");
                }

                if (body.Contains("URG-IMG-RECH", StringComparison.Ordinal))
                {
                    return Json(HttpStatusCode.OK, """{"data":{"attributes":{"estado":"RECHAZADA"}}}""");
                }

                if (body.Contains("URG-IMG-CANC", StringComparison.Ordinal))
                {
                    return Json(HttpStatusCode.OK, """{"data":{"attributes":{"folioSolicitud":"IMG-C","estado":"CANCELADA"}}}""");
                }

                return Json(HttpStatusCode.OK, """{"data":{"attributes":{"folioSolicitud":"IMG-I","estado":"INFORMADA"}}}""");
            }

            return req.RequestUri!.AbsolutePath switch
            {
                "/api/solicitudes/IMG-404" => new HttpResponseMessage(HttpStatusCode.NotFound),
                "/api/solicitudes/IMG-MIN" => Json(HttpStatusCode.OK, """{"data":{"attributes":{"realizacion":{"accessionNumber":"ACC-1"},"informe":{"impresion":"Normal"}}}}"""),
                _ => Json(HttpStatusCode.OK, """{"data":{"attributes":{"folioSolicitud":"IMG-FULL","estado":"INFORMADA","realizacion":{"realizadoEn":"2026-12-12T10:00:00Z"},"informe":{"hallazgos":"Limpio","impresion":"Sin lesiones","fechaInterpretacion":"2026-12-12T10:30:00Z","firmado":true}}}}""")
            };
        });

        var (f, g, r, o) = CrearInfra(DepartamentoExterno.Imagenologia, "http://img:5105", handler);
        var cliente = new ImagenologiaClienteHttp(f, g, r, o, NullLogger<ImagenologiaClienteHttp>.Instance);

        var cat = await cliente.ObtenerCatalogoAsync();
        Assert.Single(cat);
        Assert.Equal("RX", cat[0].Nombre);
        Assert.False(cat[0].RequiereContraste);

        SolicitudEstudioImagen Sol(string folio) => new(
            Guid.NewGuid(), folio, Guid.NewGuid(), TipoEstudioImagen.Radiografia, PrioridadEstudioImagen.Normal, Guid.NewGuid(), null);

        await Assert.ThrowsAsync<HttpRequestException>(() => cliente.CrearSolicitudAsync(Sol("URG-IMG-NULO")));
        Assert.Equal(string.Empty, (await cliente.CrearSolicitudAsync(Sol("URG-IMG-RECH"))).FolioSolicitud);
        Assert.Equal("CANCELADA", (await cliente.CrearSolicitudAsync(Sol("URG-IMG-CANC"))).Estado);
        Assert.Equal("INFORMADA", (await cliente.CrearSolicitudAsync(Sol("URG-IMG-INF"))).Estado);

        Assert.Null(await cliente.ConsultarSolicitudAsync("IMG-404"));
        Assert.Null(await cliente.ConsultarEstadoAsync("IMG-404"));

        var min = await cliente.ConsultarSolicitudAsync("IMG-MIN");
        Assert.Equal("IMG-MIN", min!.FolioSolicitud);
        Assert.Null(min.Realizacion!.RealizadoEn);
        Assert.False(min.Informe!.Firmado);

        var gen = await cliente.ConsultarEstadoAsync("IMG-FULL");
        Assert.NotNull(gen);
        Assert.Equal(EstadoSolicitud.Atendida, gen!.Estado);
    }

    // ---- FarmaciaClienteHttp (ramas nulas adicionales) ----

    [Fact]
    public async Task Farmacia_CubreAtributosNulosMotivoRechazoYEstadosRegistro()
    {
        var handler = new RespuestaHandler(req =>
        {
            if (req.RequestUri!.PathAndQuery.Contains("SOLO-CLAVE"))
            {
                return Json(HttpStatusCode.OK, """{"data":{"attributes":[{"claveMedicamento":"SOLO-CLAVE","activo":true}]}}""");
            }

            if (req.Method == HttpMethod.Post)
            {
                var body = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
                if (body.Contains("C-NULO", StringComparison.Ordinal))
                {
                    return Json(HttpStatusCode.OK, "{}");
                }

                if (body.Contains("C-CANC", StringComparison.Ordinal))
                {
                    return Json(HttpStatusCode.OK, """{"data":{"attributes":{"estado":"CANCELADA","motivoRechazo":"Duplicada"}}}""");
                }

                return Json(HttpStatusCode.OK, """{"data":{"attributes":{"folioReceta":"FAR-ENT","estado":"ENTREGADA"}}}""");
            }

            return Json(HttpStatusCode.OK, """{"data":{"attributes":{}}}""");
        });

        var (f, g, r, o) = CrearInfra(DepartamentoExterno.Farmacia, "http://far:5109", handler);
        var cliente = new FarmaciaClienteHttp(f, g, r, o, NullLogger<FarmaciaClienteHttp>.Instance);

        var med = await cliente.BuscarEnCuadroBasicoAsync("SOLO-CLAVE");
        Assert.Equal("SOLO-CLAVE", med!.Descripcion);

        SolicitudMedicamento Rec(string clave) => new(
            Guid.NewGuid(), "URG-1", Guid.NewGuid(), Guid.NewGuid(),
            [new PartidaSolicitudMedicamento(clave, "10mg", ViaAdministracion.Oral, "cada 8h", 1)], null);

        await Assert.ThrowsAsync<HttpRequestException>(() => cliente.EnviarRecetaAsync(Rec("C-NULO")));
        var canc = await cliente.EnviarRecetaAsync(Rec("C-CANC"));
        Assert.Equal("Duplicada", canc.Mensaje);
        Assert.Equal(string.Empty, canc.FolioFarmacia);

        var ent = await cliente.EnviarRecetaAsync(Rec("C-ENT"));
        Assert.Equal("ENTREGADA", ent.Estado);

        var consulta = await cliente.ConsultarRecetaAsync("FAR-DEF");
        Assert.Equal("FAR-DEF", consulta!.FolioFarmacia);
        var est = await cliente.ConsultarEstadoAsync("FAR-DEF");
        Assert.Equal("FAR-DEF", est!.FolioExterno);
    }
}
