using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Urgencias.Infrastructure;
using Urgencias.Infrastructure.ModulosExternos.Http;
using Xunit;

namespace Urgencias.Tests.Infraestructura;

/// <summary>
/// Pruebas de contrato HTTP y DI para todos los clientes reales de módulos externos:
/// Quirófano, Trabajo Social, Expediente Clínico (lectura y reportes), Banco de Sangre, Almacén y Farmacia.
/// </summary>
public sealed class ModulosExternosHttpClientesTests
{
    private sealed class CapturaHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public List<(HttpMethod Metodo, string Ruta, string? Cuerpo, string? Authorization)> Recibidas { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var cuerpo = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Recibidas.Add((request.Method, request.RequestUri!.PathAndQuery, cuerpo, request.Headers.Authorization?.ToString()));
            return responder(request);
        }
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static (IHttpClientFactory Factory, IGestorTokenModuloExterno Gestor, ISolicitudExternaRepositorio Repo, IOptionsMonitor<OpcionesModulosExternos> Opciones)
        CrearInfraestructura(DepartamentoExterno modulo, string baseUrl, HttpMessageHandler handler, string? token = "jwt-servicio-prueba")
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(ClienteModuloExternoHttpBase.NombreHttpClientSalida)
            .Returns(_ => new HttpClient(handler, disposeHandler: false));

        var repo = Substitute.For<ISolicitudExternaRepositorio>();
        repo.ObtenerOCrearAntesDeEnviarAsync(Arg.Any<SolicitudExternaRegistro>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<SolicitudExternaRegistro>());

        var gestor = Substitute.For<IGestorTokenModuloExterno>();
        gestor.ObtenerTokenAsync(Arg.Any<DepartamentoExterno>(), Arg.Any<CancellationToken>()).Returns(token);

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

    [Fact]
    public void DI_ConUsarSimuladosFalse_RegistraLosOchoClientesHttpYResuelveIModuloExternoEnScope()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["MongoDb:ConnectionString"] = "mongodb://localhost:27017",
                ["MongoDb:DatabaseName"] = "urgencias_test",
                ["ModulosExternos:UsarSimulados"] = "false"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AgregarInfrastructure(config);

        using var provider = services.BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();
        var sp = scope.ServiceProvider;

        Assert.IsType<PisoHospitalarioClienteHttp>(sp.GetRequiredService<IPisoHospitalarioCliente>());
        Assert.IsType<QuirofanoClienteHttp>(sp.GetRequiredService<IQuirofanoCliente>());
        Assert.IsType<ImagenologiaClienteHttp>(sp.GetRequiredService<IImagenologiaCliente>());
        Assert.IsType<BancoDeSangreClienteHttp>(sp.GetRequiredService<IBancoDeSangreCliente>());
        Assert.IsType<FarmaciaClienteHttp>(sp.GetRequiredService<IFarmaciaCliente>());
        Assert.IsType<ExpedienteClinicoClienteHttp>(sp.GetRequiredService<IExpedienteClinicoCliente>());
        Assert.IsType<ExpedienteReportesClienteHttp>(sp.GetRequiredService<IExpedienteReportesCliente>());
        Assert.IsType<AlmacenClienteHttp>(sp.GetRequiredService<IAlmacenCliente>());
        Assert.IsType<AlmacenAlertasClienteHttp>(sp.GetRequiredService<IAlmacenAlertasCliente>());
        Assert.IsType<TrabajoSocialClienteHttp>(sp.GetRequiredService<ITrabajoSocialCliente>());

        var modulosGenericos = sp.GetServices<IModuloExterno>().ToList();
        Assert.Equal(4, modulosGenericos.Count);
        Assert.Contains(modulosGenericos, m => m is BancoDeSangreClienteHttp);
        Assert.Contains(modulosGenericos, m => m is FarmaciaClienteHttp);
        Assert.Contains(modulosGenericos, m => m is AlmacenClienteHttp);
        Assert.Contains(modulosGenericos, m => m is ImagenologiaClienteHttp);
    }

    [Fact]
    public void DI_ConUsarSimuladosTrueYUsarHttpPorModulo_ActivaIndividualmenteCadaDepartamento()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["MongoDb:ConnectionString"] = "mongodb://localhost:27017",
                ["MongoDb:DatabaseName"] = "urgencias_test",
                ["ModulosExternos:UsarSimulados"] = "true",
                ["ModulosExternos:Modulos:PisoHospitalario:UsarHttp"] = "true",
                ["ModulosExternos:Modulos:Quirofano:UsarHttp"] = "true",
                ["ModulosExternos:Modulos:Imagenologia:UsarHttp"] = "true",
                ["ModulosExternos:Modulos:BancoDeSangre:UsarHttp"] = "true",
                ["ModulosExternos:Modulos:Farmacia:UsarHttp"] = "true",
                ["ModulosExternos:Modulos:ExpedienteClinico:UsarHttp"] = "true",
                ["ModulosExternos:Modulos:Almacen:UsarHttp"] = "true",
                ["ModulosExternos:Modulos:TrabajoSocial:UsarHttp"] = "true"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AgregarInfrastructure(config);

        using var provider = services.BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();
        var sp = scope.ServiceProvider;

        Assert.IsType<PisoHospitalarioClienteHttp>(sp.GetRequiredService<IPisoHospitalarioCliente>());
        Assert.IsType<QuirofanoClienteHttp>(sp.GetRequiredService<IQuirofanoCliente>());
        Assert.IsType<ImagenologiaClienteHttp>(sp.GetRequiredService<IImagenologiaCliente>());
        Assert.IsType<BancoDeSangreClienteHttp>(sp.GetRequiredService<IBancoDeSangreCliente>());
        Assert.IsType<FarmaciaClienteHttp>(sp.GetRequiredService<IFarmaciaCliente>());
        Assert.IsType<ExpedienteClinicoClienteHttp>(sp.GetRequiredService<IExpedienteClinicoCliente>());
        Assert.IsType<ExpedienteReportesClienteHttp>(sp.GetRequiredService<IExpedienteReportesCliente>());
        Assert.IsType<AlmacenClienteHttp>(sp.GetRequiredService<IAlmacenCliente>());
        Assert.IsType<AlmacenAlertasClienteHttp>(sp.GetRequiredService<IAlmacenAlertasCliente>());
        Assert.IsType<TrabajoSocialClienteHttp>(sp.GetRequiredService<ITrabajoSocialCliente>());
    }

    [Fact]
    public async Task Quirofano_EnviarSolicitud_FormateaObjetosAvisoSinJsonCrudo()
    {
        var handler = new CapturaHandler(_ => Json(HttpStatusCode.Created, """
            {
              "data": {
                "type": "solicitudCirugia",
                "attributes": {
                  "folioSolicitud": "QX-SOL-2026-001",
                  "estado": "SOLICITADA",
                  "fechaSolicitud": "2026-12-10T23:00:00",
                  "avisos": [
                    { "folioSolicitud": "QX-SOL-2026-000", "estado": "SOLICITADA", "detalle": "Paciente ya tiene solicitud previa" }
                  ]
                }
              }
            }
            """));
        var (factory, gestor, repo, opciones) = CrearInfraestructura(DepartamentoExterno.Quirofano, "http://quirofano:5107", handler);
        var cliente = new QuirofanoClienteHttp(factory, gestor, repo, opciones, NullLogger<QuirofanoClienteHttp>.Instance);

        var acuse = await cliente.EnviarSolicitudCirugiaAsync(new SolicitudCirugia(
            Guid.Parse("11111111-1111-4111-8111-111111111111"),
            "URG-2026-0001",
            Guid.Parse("22222222-2222-4222-8222-222222222222"),
            Guid.Parse("33333333-3333-4333-8333-333333333333"),
            "APEND-01",
            "Apendicitis aguda",
            "K35.8",
            TipoCirugia.Emergencia,
            28,
            false,
            false,
            null,
            null,
            []));

        Assert.Equal("QX-SOL-2026-001", acuse.FolioSolicitud);
        var aviso = Assert.Single(acuse.Avisos);
        Assert.Equal("QX-SOL-2026-000: Paciente ya tiene solicitud previa", aviso);
    }

    [Fact]
    public async Task TrabajoSocial_ValidarDerechohabienciaYEnviarAviso_CumpleContratoReal()
    {
        var pacienteId = Guid.Parse("44444444-4444-4444-8444-444444444444");
        var handler = new CapturaHandler(req =>
        {
            if (req.Method == HttpMethod.Get && req.RequestUri!.AbsolutePath == $"/api/trabajo-social/pacientes/{pacienteId:D}/derechohabiencia")
            {
                return Json(HttpStatusCode.OK, """
                    {"data":{"type":"derechohabiencia","attributes":{"pacienteId":"44444444-4444-4444-8444-444444444444","institucion":"ISSSTE","estado":"Vigente"}}}
                    """);
            }

            if (req.Method == HttpMethod.Post && req.RequestUri!.AbsolutePath == "/api/externa/v1/avisos")
            {
                return Json(HttpStatusCode.Created, """
                    {"data":{"type":"aviso","attributes":{"folioAviso":"TS-AV-2026-000001","estado":"RECIBIDO"}}}
                    """);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var (factory, gestor, repo, opciones) = CrearInfraestructura(DepartamentoExterno.TrabajoSocial, "http://ts:5080", handler, token: null);
        var cliente = new TrabajoSocialClienteHttp(factory, gestor, repo, opciones, NullLogger<TrabajoSocialClienteHttp>.Instance);

        var dh = await cliente.ValidarDerechohabienciaAsync(pacienteId);
        Assert.Equal(EstadoDerechohabiencia.Vigente, dh.Estado);
        Assert.Equal("ISSSTE", dh.TipoDerechohabiente);

        var acuse = await cliente.EnviarNotificacionAsync(new SolicitudNotificacionTrabajoSocial(
            TipoNotificacionTrabajoSocial.CasoMedicoLegal,
            pacienteId,
            "URG-20261210-001",
            "Lesión por arma blanca",
            true,
            "Recepcionista 1"));

        Assert.Equal("TS-AV-2026-000001", acuse.FolioNotificacion);

        var post = handler.Recibidas.Single(r => r.Metodo == HttpMethod.Post);
        Assert.Equal("/api/externa/v1/avisos", post.Ruta);
        using var doc = JsonDocument.Parse(post.Cuerpo!);
        var attrs = doc.RootElement.GetProperty("data").GetProperty("attributes");
        Assert.Equal("URG", attrs.GetProperty("moduloOrigen").GetString());
        Assert.Equal("CASO_MEDICO_LEGAL", attrs.GetProperty("tipoAviso").GetString());
        Assert.Equal("URG-20261210-001", attrs.GetProperty("folioReferencia").GetString());
        Assert.True(attrs.GetProperty("requiereMinisterioPublico").GetBoolean());
    }

    [Fact]
    public async Task ExpedienteClinico_BuscarYRegistrarProvisional_CumpleExp2Exp3Exp4()
    {
        var pacienteId = Guid.Parse("55555555-5555-4555-8555-555555555555");
        var provisionalId = Guid.Parse("66666666-6666-4666-8666-666666666666");

        var handler = new CapturaHandler(req =>
        {
            if (req.Method == HttpMethod.Get && req.RequestUri!.AbsolutePath == $"/api/pacientes/{pacienteId:D}")
            {
                return Json(HttpStatusCode.OK, """
                    {"data":{"type":"paciente","attributes":{"pacienteUuid":"55555555-5555-4555-8555-555555555555","nombre":"Ana","apellidoPaterno":"López","apellidoMaterno":"Ruiz","fechaNacimiento":"1990-05-12","sexo":"F","estadoExpediente":"ACTIVO"}}}
                    """);
            }

            if (req.Method == HttpMethod.Get && req.RequestUri!.AbsolutePath == $"/api/pacientes/{pacienteId:D}/resumen-clinico")
            {
                return Json(HttpStatusCode.OK, """
                    {"data":{"type":"resumenClinico","attributes":{"pacienteUuid":"55555555-5555-4555-8555-555555555555","edadAnios":36,"edadAproximada":false,"sexo":"F","grupoSanguineo":"O","rh":"POSITIVO","alergias":[{"sustancia":"Penicilina","reaccion":"Rash","gravedad":"GRAVE"}],"padecimientosCronicos":[{"codigoCie10":"E11.9","descripcion":"Diabetes tipo 2"}]}}}
                    """);
            }

            if (req.Method == HttpMethod.Post && req.RequestUri!.AbsolutePath == "/api/pacientes")
            {
                return Json(HttpStatusCode.Created, """
                    {"data":{"type":"paciente","attributes":{"pacienteUuid":"66666666-6666-4666-8666-666666666666","numeroExpediente":"EXP-2026-99","estadoExpediente":"ACTIVO","identidadProvisional":true}}}
                    """);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var (factory, gestor, repo, opciones) = CrearInfraestructura(DepartamentoExterno.ExpedienteClinico, "http://expediente:5104", handler);
        var cliente = new ExpedienteClinicoClienteHttp(factory, gestor, repo, opciones, NullLogger<ExpedienteClinicoClienteHttp>.Instance);

        var paciente = await cliente.BuscarPacientePorUuidAsync(pacienteId);
        Assert.NotNull(paciente);
        Assert.Equal("Ana López Ruiz", paciente!.NombreCompleto);
        Assert.Equal(36, paciente.EdadAnios);
        Assert.Equal(GrupoSanguineo.O, paciente.GrupoSanguineo);
        Assert.Equal(FactorRh.Positivo, paciente.FactorRh);
        Assert.Contains("Penicilina (GRAVE)", paciente.Alergias);
        Assert.Contains("E11.9 Diabetes tipo 2", paciente.AntecedentesCronicos);

        var nuevoUuid = await cliente.RegistrarPacienteProvisionalAsync(new SolicitudPacienteProvisional(
            "URG-PROV-20261211-0001", "Hombre aprox 40 años", "Masculino", 40));
        Assert.Equal(provisionalId, nuevoUuid);

        var post = handler.Recibidas.Single(r => r.Metodo == HttpMethod.Post);
        Assert.Equal("/api/pacientes", post.Ruta);
        using var doc = JsonDocument.Parse(post.Cuerpo!);
        var attrs = doc.RootElement.GetProperty("data").GetProperty("attributes");
        Assert.False(attrs.GetProperty("identificado").GetBoolean());
        Assert.Equal("M", attrs.GetProperty("sexo").GetString());
        Assert.Equal(40, attrs.GetProperty("edadAproximadaAnios").GetInt32());

        Assert.True(await cliente.VincularPacienteProvisionalAsync(provisionalId, pacienteId));
    }

    [Fact]
    public async Task ExpedienteReportes_EnviarDocumentoYFallecimiento409_ManejaContratoReal()
    {
        var handler = new CapturaHandler(req =>
        {
            if (req.RequestUri!.AbsolutePath == "/api/documentos-clinicos")
            {
                return Json(HttpStatusCode.Created, """{"data":{"type":"documentoClinico","attributes":{"folioDocumento":"DOC-2026-0001","estado":"FIRMADO"}}}""");
            }

            if (req.RequestUri!.AbsolutePath == "/api/fallecimientos")
            {
                return Json(HttpStatusCode.Conflict, """{"errors":[{"code":"PACIENTE_FALLECIDO","detail":"Ya registrado"}]}""");
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var (factory, gestor, repo, opciones) = CrearInfraestructura(DepartamentoExterno.ExpedienteClinico, "http://expediente:5104", handler);
        var cliente = new ExpedienteReportesClienteHttp(factory, gestor, repo, opciones, NullLogger<ExpedienteReportesClienteHttp>.Instance);

        var acuseDoc = await cliente.EnviarDocumentoClinicoAsync(new DocumentoClinicoExpediente(
            "URG-REP-001", Guid.Parse("55555555-5555-4555-8555-555555555555"),
            "REPORTE_ATENCION_URGENCIAS", null, Guid.Parse("33333333-3333-4333-8333-333333333333"),
            DateTime.UtcNow, new { resumen = "Alta" }));
        Assert.Equal("DOC-2026-0001", acuseDoc.FolioDocumento);

        var acuseFall = await cliente.RegistrarFallecimientoAsync(new FallecimientoExpediente(
            "URG-FAL-001", Guid.Parse("55555555-5555-4555-8555-555555555555"),
            DateTime.UtcNow, "I21.9", "IAM", Guid.Parse("33333333-3333-4333-8333-333333333333"), null));
        Assert.Equal("YA_REGISTRADO", acuseFall.Estado);
    }

    [Fact]
    public async Task BancoDeSangre_DisponibilidadCrearAdicionalesYConsultar_CumpleApiV1()
    {
        var handler = new CapturaHandler(req =>
        {
            if (req.RequestUri!.PathAndQuery == "/api/v1/disponibilidad?componente=ERITROCITOS")
            {
                return Json(HttpStatusCode.OK, """{"componente":"ERITROCITOS","disponibles":4,"consultadoEn":"2026-12-11T00:00:00Z"}""");
            }

            if (req.RequestUri!.PathAndQuery == "/api/v1/disponibilidad?componente=CRIOPRECIPITADO")
            {
                return Json(HttpStatusCode.OK, """{"componente":"CRIOPRECIPITADO","disponibles":0,"consultadoEn":"2026-12-11T00:00:00Z"}""");
            }

            if (req.Method == HttpMethod.Post && req.RequestUri!.AbsolutePath == "/api/v1/solicitudes")
            {
                return Json(HttpStatusCode.Created, """{"folio":"SOL-0001","estado":"recibida"}""");
            }

            if (req.Method == HttpMethod.Post && req.RequestUri!.AbsolutePath == "/api/v1/solicitudes/SOL-0001/adicionales")
            {
                return Json(HttpStatusCode.Created, """{"folio":"SOL-0002","folioOriginal":"SOL-0001","estado":"recibida"}""");
            }

            if (req.Method == HttpMethod.Get && req.RequestUri!.AbsolutePath == "/api/v1/solicitudes/SOL-0001")
            {
                return Json(HttpStatusCode.OK, """{"folio":"SOL-0001","estado":"entregada","solicitadas":2,"entregadas":2,"pendientesDeEntrega":0}""");
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var (factory, gestor, repo, opciones) = CrearInfraestructura(DepartamentoExterno.BancoDeSangre, "https://banco:7035", handler);
        var cliente = new BancoDeSangreClienteHttp(factory, gestor, repo, opciones, NullLogger<BancoDeSangreClienteHttp>.Instance);

        Assert.True(await cliente.ConsultarDisponibilidadAsync(ComponenteSanguineo.Eritrocitos, null, null));
        Assert.False(await cliente.ConsultarDisponibilidadAsync(ComponenteSanguineo.Crioprecipitado, null, null));

        var acuse = await cliente.CrearSolicitudAsync(new SolicitudSangre(
            Guid.Parse("77777777-7777-4777-8777-777777777777"),
            Guid.Parse("22222222-2222-4222-8222-222222222222"),
            ComponenteSanguineo.Eritrocitos,
            2,
            PrioridadSangre.Urgente,
            Guid.Parse("88888888-8888-4888-8888-888888888888")));
        Assert.Equal("SOL-0001", acuse.Folio);

        var adicional = await cliente.SolicitarAdicionalesAsync("SOL-0001", new AdicionalSangre(
            Guid.Parse("99999999-9999-4999-8999-999999999999"),
            1,
            ComponenteSanguineo.Eritrocitos,
            PrioridadSangre.Urgente));
        Assert.Equal("SOL-0002", adicional.Folio);

        var postAdicional = handler.Recibidas.Single(r => r.Ruta == "/api/v1/solicitudes/SOL-0001/adicionales");
        using var doc = JsonDocument.Parse(postAdicional.Cuerpo!);
        Assert.Equal("ERITROCITOS", doc.RootElement.GetProperty("componente").GetString());
        Assert.Equal("URGENTE", doc.RootElement.GetProperty("prioridad").GetString());

        var estado = await cliente.ConsultarSolicitudAsync("SOL-0001");
        Assert.Equal(2, estado!.Entregadas);
        var generico = await cliente.ConsultarEstadoAsync("SOL-0001");
        Assert.Equal(EstadoSolicitud.Atendida, generico!.Estado);
    }

    [Fact]
    public async Task Almacen_CatalogoRequisicionSeguimientoYAcuse_CumpleContratoReal()
    {
        var partidaSalidaId = Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa");
        var handler = new CapturaHandler(req =>
        {
            if (req.RequestUri!.PathAndQuery == "/api/catalogo/insumos?q=IN")
            {
                return Json(HttpStatusCode.OK, """[{"clave":"INS-GASA-10","nombre":"Gasa estéril","unidadBase":"paquete"}]""");
            }

            if (req.Method == HttpMethod.Post && req.RequestUri!.AbsolutePath == "/api/solicitudes-insumos")
            {
                return Json(HttpStatusCode.Created, """{"data":{"type":"requisicion","attributes":{"folio":"SOL-ALM-001"}}}""");
            }

            if (req.Method == HttpMethod.Get && req.RequestUri!.AbsolutePath == "/api/solicitudes-insumos/SOL-ALM-001/seguimiento")
            {
                return Json(HttpStatusCode.OK, """
                    {"folio":"SOL-ALM-001","estado":"SURTIDA","partidas":[{"clave":"INS-GASA-10","solicitada":10,"aprobada":10,"despachada":10,"entregada":0,"cancelada":0,"pendiente":0}],"comprobantes":[{"folio":"SAL-001","despachadoEn":"2026-12-10T22:00:00"}]}
                    """);
            }

            if (req.Method == HttpMethod.Get && req.RequestUri!.AbsolutePath == "/api/solicitudes-insumos/SOL-ALM-001/comprobantes/SAL-001")
            {
                return Json(HttpStatusCode.OK, $$"""{"folio":"SAL-001","partidas":[{"partidaSalidaId":"{{partidaSalidaId:D}}","clave":"INS-GASA-10","cantidadSurtida":10}]}""");
            }

            if (req.Method == HttpMethod.Post && req.RequestUri!.AbsolutePath == "/api/salidas/SAL-001/acuse")
            {
                return Json(HttpStatusCode.OK, """{"folioSalida":"SAL-001","aceptada":8,"rechazada":2}""");
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var (factory, gestor, repo, opciones) = CrearInfraestructura(DepartamentoExterno.Almacen, "http://almacen:5106", handler);
        opciones.CurrentValue.Modulos[nameof(DepartamentoExterno.Almacen)].AreaSolicitanteId = AlmacenClienteHttp.AreaSolicitanteIdPorDefecto;
        var cliente = new AlmacenClienteHttp(factory, gestor, repo, opciones, NullLogger<AlmacenClienteHttp>.Instance);

        var catalogo = await cliente.ObtenerCatalogoAsync();
        Assert.Single(catalogo);
        Assert.Equal("INS-GASA-10", catalogo[0].Clave);

        var acuse = await cliente.CrearSolicitudAsync(new SolicitudInsumosAlmacen(
            Guid.Parse("bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb"),
            PrioridadInsumos.Urgente,
            [new PartidaSolicitudInsumo("INS-GASA-10", 10)]));
        Assert.Equal("SOL-ALM-001", acuse.Folio);

        var seg = await cliente.ConsultarSeguimientoAsync("SOL-ALM-001");
        Assert.Equal("SURTIDA", seg!.Estado);
        Assert.Contains("SAL-001", seg.Comprobantes);

        var estadoRec = await cliente.ConfirmarRecepcionAsync("SOL-ALM-001", new AcuseRecepcionInsumos(
            "SAL-001", "Enf. Ana", "URG_ENFERMERO", Guid.Parse("33333333-3333-4333-8333-333333333333"),
            [new PartidaAceptadaInsumo("INS-GASA-10", 8)], "2 paquetes dañados"));
        Assert.Equal("RECIBIDA", estadoRec);

        var postAcuse = handler.Recibidas.Single(r => r.Ruta == "/api/salidas/SAL-001/acuse");
        using var doc = JsonDocument.Parse(postAcuse.Cuerpo!);
        var p0 = doc.RootElement.GetProperty("partidas")[0];
        Assert.Equal(partidaSalidaId.ToString("D"), p0.GetProperty("partidaSalidaId").GetString());
        Assert.Equal(8, p0.GetProperty("aceptada").GetInt32());
        Assert.Equal(2, p0.GetProperty("rechazada").GetInt32());
    }

    [Fact]
    public async Task AlmacenAlertas_AcusarAlerta_MandaJwtDeLaPersonaYPersonalUuid()
    {
        var alertaId = "11111111-2222-4333-8444-555555555555";
        var personalUuid = Guid.Parse("33333333-3333-4333-8333-333333333333");
        var handler = new CapturaHandler(_ => new HttpResponseMessage(HttpStatusCode.NoContent));
        var (factory, gestor, repo, opciones) = CrearInfraestructura(DepartamentoExterno.Almacen, "http://almacen:5106", handler);
        var cliente = new AlmacenAlertasClienteHttp(factory, gestor, repo, opciones, NullLogger<AlmacenAlertasClienteHttp>.Instance);

        await cliente.AcusarAlertaAsync(alertaId, personalUuid, "jwt-de-la-enfermera");

        var req = Assert.Single(handler.Recibidas);
        Assert.Equal($"/api/alertas-insumos/{alertaId}/acuse", req.Ruta);
        Assert.Equal("Bearer jwt-de-la-enfermera", req.Authorization);
        using var doc = JsonDocument.Parse(req.Cuerpo!);
        Assert.Equal(personalUuid.ToString("D"), doc.RootElement.GetProperty("personalUuid").GetString());
    }

    [Fact]
    public async Task Farmacia_BuscarEnviarYConsultarReceta_CumpleContratoFar1Far3Far4()
    {
        var handler = new CapturaHandler(req =>
        {
            if (req.RequestUri!.PathAndQuery == "/api/medicamentos?claveMedicamento=010000024200")
            {
                return Json(HttpStatusCode.OK, """
                    {"data":{"type":"medicamentos","attributes":[{"claveMedicamento":"010000024200","nombreGenerico":"Paracetamol","concentracion":"500 mg","presentacion":"Tableta","activo":true}]}}
                    """);
            }

            if (req.Method == HttpMethod.Post && req.RequestUri!.AbsolutePath == "/api/recetas")
            {
                return Json(HttpStatusCode.Created, """
                    {"data":{"type":"receta","attributes":{"folioReceta":"FAR-REC-2026-0001","estado":"LISTA_PARA_RECOGER"}}}
                    """);
            }

            if (req.Method == HttpMethod.Get && req.RequestUri!.AbsolutePath == "/api/recetas/FAR-REC-2026-0001")
            {
                return Json(HttpStatusCode.OK, """
                    {"data":{"type":"receta","attributes":{"folioReceta":"FAR-REC-2026-0001","estado":"ENTREGADA","fechaActualizacion":"2026-12-11T00:05:00Z"}}}
                    """);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var (factory, gestor, repo, opciones) = CrearInfraestructura(DepartamentoExterno.Farmacia, "http://farmacia:5109", handler);
        var cliente = new FarmaciaClienteHttp(factory, gestor, repo, opciones, NullLogger<FarmaciaClienteHttp>.Instance);

        var med = await cliente.BuscarEnCuadroBasicoAsync("010000024200");
        Assert.NotNull(med);
        Assert.Equal("010000024200", med!.Clave);
        Assert.Contains("Paracetamol", med.Descripcion);

        var acuse = await cliente.EnviarRecetaAsync(new SolicitudMedicamento(
            Guid.Parse("cccccccc-cccc-4ccc-8ccc-cccccccccccc"),
            "URG-20261211-001",
            Guid.Parse("22222222-2222-4222-8222-222222222222"),
            Guid.Parse("33333333-3333-4333-8333-333333333333"),
            [new PartidaSolicitudMedicamento("010000024200", "500 mg", ViaAdministracion.Oral, "Cada 8 horas", 9)],
            "Tomar con alimentos"));
        Assert.Equal("FAR-REC-2026-0001", acuse.FolioFarmacia);
        Assert.Equal("LISTA_PARA_RECOGER", acuse.Estado);

        var post = handler.Recibidas.Single(r => r.Metodo == HttpMethod.Post);
        using var doc = JsonDocument.Parse(post.Cuerpo!);
        var attrs = doc.RootElement.GetProperty("data").GetProperty("attributes");
        Assert.Equal("URG", attrs.GetProperty("moduloOrigen").GetString());
        Assert.Equal("ORDINARIA", attrs.GetProperty("tipoReceta").GetString());
        Assert.Equal(8, attrs.GetProperty("partidas")[0].GetProperty("frecuenciaHoras").GetInt32());

        var consulta = await cliente.ConsultarRecetaAsync("FAR-REC-2026-0001");
        Assert.Equal("ENTREGADA", consulta!.Estado);

        var estado = await cliente.ConsultarEstadoAsync("FAR-REC-2026-0001");
        Assert.Equal(EstadoSolicitud.Atendida, estado!.Estado);
    }
}
