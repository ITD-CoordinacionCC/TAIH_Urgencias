using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Urgencias.Application.Comun.Excepciones;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Urgencias.Infrastructure.ModulosExternos.Http;
using Urgencias.Web.Middleware;
using Xunit;

namespace Urgencias.Tests.Infraestructura;

/// <summary>
/// Casos límite y ramas de error de GestorTokenModuloExterno, ClienteModuloExternoHttpBase,
/// todos los clientes HTTP de módulos externos y ManejadorExcepcionesApiMiddleware.
/// </summary>
public sealed class ModulosExternosHttpEdgeCasesTests
{
    private sealed class DelegatingHandlerPrueba(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder)
        : HttpMessageHandler
    {
        public List<(HttpMethod Metodo, string Ruta, string? Cuerpo)> Peticiones { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var cuerpo = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Peticiones.Add((request.Method, request.RequestUri!.PathAndQuery, cuerpo));
            return await responder(request, cancellationToken);
        }
    }

    private sealed class ClienteBasePrueba(
        IHttpClientFactory factory,
        IGestorTokenModuloExterno gestor,
        ISolicitudExternaRepositorio repo,
        IOptionsMonitor<OpcionesModulosExternos> opciones)
        : ClienteModuloExternoHttpBase(DepartamentoExterno.Almacen, factory, gestor, repo, opciones, NullLogger.Instance)
    {
        public Task<(SolicitudExternaRegistro Registro, JsonElement Respuesta)> EnviarAsync(SolicitudExternaRegistro reg) =>
            EnviarConRegistroPrevioAsync<object, JsonElement>(reg, "/api/test", new { ok = true }, _ => ("F-1", EstadoSolicitudExternaRegistro.Enviada, "OK"));
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static (IHttpClientFactory Factory, IGestorTokenModuloExterno Gestor, ISolicitudExternaRepositorio Repo, IOptionsMonitor<OpcionesModulosExternos> Opciones)
        CrearInfra(DepartamentoExterno modulo, string baseUrl, HttpMessageHandler handler, int maxReintentos = 0, int timeoutSeg = 5)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(handler, disposeHandler: false));

        var repo = Substitute.For<ISolicitudExternaRepositorio>();
        repo.ObtenerOCrearAntesDeEnviarAsync(Arg.Any<SolicitudExternaRegistro>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<SolicitudExternaRegistro>());

        var gestor = Substitute.For<IGestorTokenModuloExterno>();
        gestor.ObtenerTokenAsync(Arg.Any<DepartamentoExterno>(), Arg.Any<CancellationToken>()).Returns("tok-prueba");

        var opciones = new OpcionesModulosExternos
        {
            Modulos =
            {
                [modulo.ToString()] = new OpcionesModuloExterno
                {
                    BaseUrl = baseUrl,
                    TimeoutSegundos = timeoutSeg,
                    MaxReintentos = maxReintentos
                }
            }
        };
        var monitor = Substitute.For<IOptionsMonitor<OpcionesModulosExternos>>();
        monitor.CurrentValue.Returns(opciones);

        return (factory, gestor, repo, monitor);
    }

    private static GestorTokenModuloExterno CrearGestor(OpcionesModuloExterno config, HttpMessageHandler handler)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GestorTokenModuloExterno.NombreHttpClientTokens)
            .Returns(_ => new HttpClient(handler, disposeHandler: false));

        var opciones = new OpcionesModulosExternos { Modulos = { [nameof(DepartamentoExterno.Farmacia)] = config } };
        var monitor = Substitute.For<IOptionsMonitor<OpcionesModulosExternos>>();
        monitor.CurrentValue.Returns(opciones);

        return new GestorTokenModuloExterno(factory, monitor, NullLogger<GestorTokenModuloExterno>.Instance);
    }

    // ---- GestorTokenModuloExterno ----

    [Fact]
    public async Task GestorToken_TokenFijoYTokenUrlVacia_NoHacenPeticionHttp()
    {
        var handler = new DelegatingHandlerPrueba((_, _) => throw new InvalidOperationException("No debía llamarse"));

        var conFijo = CrearGestor(new OpcionesModuloExterno { BaseUrl = "http://far:5109", TokenFijo = "  jwt-fijo  " }, handler);
        Assert.Equal("jwt-fijo", await conFijo.ObtenerTokenAsync(DepartamentoExterno.Farmacia));

        var sinUrl = CrearGestor(new OpcionesModuloExterno { BaseUrl = "http://far:5109", TokenUrl = string.Empty }, handler);
        Assert.Null(await sinUrl.ObtenerTokenAsync(DepartamentoExterno.Farmacia));
    }

    [Fact]
    public async Task GestorToken_SinCredenciales_LanzaInvalidOperationException()
    {
        var handler = new DelegatingHandlerPrueba((_, _) => Task.FromResult(Json(HttpStatusCode.OK, "{}")));
        var gestor = CrearGestor(new OpcionesModuloExterno { BaseUrl = "http://far:5109", TokenUrl = "/token", ClientId = "", ClientSecret = "" }, handler);

        await Assert.ThrowsAsync<InvalidOperationException>(() => gestor.ObtenerTokenAsync(DepartamentoExterno.Farmacia));
    }

    [Fact]
    public async Task GestorToken_JsonYContratoDataAttributes_LeeAccessTokenYScopeEnForm()
    {
        var handlerJson = new DelegatingHandlerPrueba((_, _) => Task.FromResult(
            Json(HttpStatusCode.OK, """{"data":{"attributes":{"accessToken":"tok-sobre","expiresIn":120}}}""")));
        var gestorJson = CrearGestor(new OpcionesModuloExterno
        {
            BaseUrl = "http://far:5109",
            TokenUrl = "http://auth:5001/connect/token",
            ClientId = "urg",
            ClientSecret = "sec",
            Scope = "far.read",
            TokenComoJson = true
        }, handlerJson);

        Assert.Equal("tok-sobre", await gestorJson.ObtenerTokenAsync(DepartamentoExterno.Farmacia));
        Assert.Contains("client_credentials", handlerJson.Peticiones[0].Cuerpo);

        var handlerForm = new DelegatingHandlerPrueba((_, _) => Task.FromResult(
            Json(HttpStatusCode.OK, """{"token":"tok-plano"}""")));
        var gestorForm = CrearGestor(new OpcionesModuloExterno
        {
            BaseUrl = "http://far:5109",
            TokenUrl = "/oauth/token",
            ClientId = "urg",
            ClientSecret = "sec",
            Scope = "scope.urg"
        }, handlerForm);

        Assert.Equal("tok-plano", await gestorForm.ObtenerTokenAsync(DepartamentoExterno.Farmacia));
        Assert.Contains("scope=scope.urg", handlerForm.Peticiones[0].Cuerpo);
    }

    [Fact]
    public async Task GestorToken_ErroresHttpYCuerpoInvalido_LanzanExcepcion()
    {
        var handler401 = new DelegatingHandlerPrueba((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized)));
        var gestor401 = CrearGestor(new OpcionesModuloExterno
        {
            BaseUrl = "http://far:5109",
            TokenUrl = "/token",
            ClientId = "urg",
            ClientSecret = "sec"
        }, handler401);
        await Assert.ThrowsAsync<HttpRequestException>(() => gestor401.ObtenerTokenAsync(DepartamentoExterno.Farmacia));

        var handlerSinToken = new DelegatingHandlerPrueba((_, _) => Task.FromResult(Json(HttpStatusCode.OK, "[]")));
        var gestorSinToken = CrearGestor(new OpcionesModuloExterno
        {
            BaseUrl = "http://far:5109",
            TokenUrl = "/token",
            ClientId = "urg",
            ClientSecret = "sec"
        }, handlerSinToken);
        await Assert.ThrowsAsync<InvalidOperationException>(() => gestorSinToken.ObtenerTokenAsync(DepartamentoExterno.Farmacia));
    }

    // ---- ClienteModuloExternoHttpBase ----

    [Fact]
    public async Task ClienteBase_4xxMarcaRechazada_YParsearErroresCubreTodosLosFormatos()
    {
        var handler = new DelegatingHandlerPrueba((_, _) => Task.FromResult(
            Json(HttpStatusCode.UnprocessableEntity, """{"code":"DATOS_MAL","detail":"Falta clave"}""")));
        var (factory, gestor, repo, opciones) = CrearInfra(DepartamentoExterno.Almacen, "http://alm:5106", handler);
        var cliente = new ClienteBasePrueba(factory, gestor, repo, opciones);
        var reg = new SolicitudExternaRegistro { Modulo = DepartamentoExterno.Almacen, UidOrigen = Guid.NewGuid() };

        var ex = await Assert.ThrowsAsync<ModuloExternoHttpException>(() => cliente.EnviarAsync(reg));
        Assert.Equal(DepartamentoExterno.Almacen, ex.Modulo);
        Assert.Single(ex.Errores);
        Assert.Equal(EstadoSolicitudExternaRegistro.Rechazada, reg.Estado);

        Assert.Empty(ClienteModuloExternoHttpBase.ParsearErroresJson("   "));
        Assert.Equal("err-es", ClienteModuloExternoHttpBase.ParsearErroresJson("""{"errores":["err-es"]}""")[0].Detail);
        Assert.Equal(400, ClienteModuloExternoHttpBase.ParsearErroresJson(new string('X', 500))[0].Detail.Length);
        var sinErrores = new ModuloExternoHttpException(DepartamentoExterno.Almacen, HttpStatusCode.BadRequest, []);
        Assert.Contains("400", sinErrores.Message);
    }

    [Fact]
    public async Task ClienteBase_TimeoutYErrorDeRed_ReintentanYReportanCorrectamente()
    {
        var intentosRed = 0;
        var handlerRed = new DelegatingHandlerPrueba((_, _) =>
        {
            intentosRed++;
            if (intentosRed == 1)
            {
                throw new HttpRequestException("fallo red");
            }

            return Task.FromResult(Json(HttpStatusCode.OK, """{"ok":true}"""));
        });
        var (f1, g1, r1, o1) = CrearInfra(DepartamentoExterno.Almacen, "http://alm:5106", handlerRed, maxReintentos: 1);
        var c1 = new ClienteBasePrueba(f1, g1, r1, o1);
        var (reg1, _) = await c1.EnviarAsync(new SolicitudExternaRegistro { Modulo = DepartamentoExterno.Almacen, UidOrigen = Guid.NewGuid() });
        Assert.Equal(EstadoSolicitudExternaRegistro.Enviada, reg1.Estado);
        Assert.Equal(2, intentosRed);

        var handlerTimeout = new DelegatingHandlerPrueba(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
            return Json(HttpStatusCode.OK, "{}");
        });
        var (f2, g2, r2, o2) = CrearInfra(DepartamentoExterno.Almacen, "http://alm:5106", handlerTimeout, maxReintentos: 0, timeoutSeg: 1);
        var c2 = new ClienteBasePrueba(f2, g2, r2, o2);
        var reg2 = new SolicitudExternaRegistro { Modulo = DepartamentoExterno.Almacen, UidOrigen = Guid.NewGuid() };
        await Assert.ThrowsAsync<TimeoutException>(() => c2.EnviarAsync(reg2));
        Assert.Equal(EstadoSolicitudExternaRegistro.Pendiente, reg2.Estado);
    }

    // ---- Almacén y Alertas ----

    [Fact]
    public async Task Almacen_CasosLimiteCatalogoSeguimientoComprobanteYEstado()
    {
        var handler = new DelegatingHandlerPrueba((req, _) =>
        {
            if (req.RequestUri!.PathAndQuery == "/api/catalogo/insumos?q=IN")
            {
                return Task.FromResult(Json(HttpStatusCode.OK, "[]"));
            }

            if (req.RequestUri!.PathAndQuery == "/api/catalogo/insumos?q=de")
            {
                return Task.FromResult(Json(HttpStatusCode.OK, """[{"clave":"INS-01","nombre":null,"unidadBase":null}]"""));
            }

            if (req.RequestUri!.AbsolutePath == "/api/solicitudes-insumos/SOL-OK/seguimiento")
            {
                return Task.FromResult(Json(HttpStatusCode.OK, """{"data":{"folio":"SOL-OK","estado":"RECIBIDA","comprobantes":["SAL-9"]}}"""));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        });

        var (factory, gestor, repo, opciones) = CrearInfra(DepartamentoExterno.Almacen, "http://alm:5106", handler);
        var cliente = new AlmacenClienteHttp(factory, gestor, repo, opciones, NullLogger<AlmacenClienteHttp>.Instance);

        var cat = await cliente.ObtenerCatalogoAsync();
        Assert.Single(cat);
        Assert.Equal("pieza", cat[0].Unidad);

        Assert.Null(await cliente.ConsultarSeguimientoAsync("NO-EXISTE"));
        Assert.Null(await cliente.ConsultarEstadoAsync("NO-EXISTE"));

        var estado = await cliente.ConsultarEstadoAsync("SOL-OK");
        Assert.NotNull(estado);
        Assert.Equal(EstadoSolicitud.Atendida, estado!.Estado);

        await Assert.ThrowsAsync<HttpRequestException>(() => cliente.ConfirmarRecepcionAsync(
            "SOL-OK", new AcuseRecepcionInsumos("SAL-404", "Enf", "ENF", Guid.NewGuid(), [], null)));

        using var docPlano = JsonDocument.Parse("""{"folio":"F-PLANO"}""");
        Assert.Equal("F-PLANO", AlmacenClienteHttp.ExtraerFolioRequisicion(docPlano.RootElement));
        using var docData = JsonDocument.Parse("""{"data":{"folio":"F-DATA"}}""");
        Assert.Equal("F-DATA", AlmacenClienteHttp.ExtraerFolioRequisicion(docData.RootElement));
    }

    [Fact]
    public async Task AlmacenAlertas_ListarYErroresDeAcuse()
    {
        var handler = new DelegatingHandlerPrueba((req, _) =>
        {
            if (req.Method == HttpMethod.Get)
            {
                return Task.FromResult(Json(HttpStatusCode.OK, """
                    {
                      "data": [
                        "ignorar",
                        {"id":"a1","attributes":{"insumo":{"nombre":"Guantes"},"disponibilidad":{"cantidad":5,"unidad":"cajas","estado":"BAJO"},"fechaDeteccion":"2026-12-12T08:00:00Z"}},
                        {"alertaId":"a2","insumo":"Jeringa","disponibilidad":0},
                        {"sinId":true}
                      ]
                    }
                    """));
            }

            return Task.FromResult(Json(HttpStatusCode.Forbidden, """{"errors":["Sin permiso"]}"""));
        });

        var (factory, gestor, repo, opciones) = CrearInfra(DepartamentoExterno.Almacen, "http://alm:5106", handler);
        var cliente = new AlmacenAlertasClienteHttp(factory, gestor, repo, opciones, NullLogger<AlmacenAlertasClienteHttp>.Instance);

        var alertas = await cliente.ListarAlertasPendientesAsync();
        Assert.Equal(2, alertas.Count);
        Assert.Equal("Guantes", alertas[0].Insumo);
        Assert.Contains("5 cajas BAJO", alertas[0].Disponibilidad);
        Assert.Equal("0", alertas[1].Disponibilidad);

        using var noLista = JsonDocument.Parse("""{"ok":true}""");
        Assert.Empty(AlmacenAlertasClienteHttp.LeerAlertas(noLista.RootElement));

        var ex401 = await Assert.ThrowsAsync<HttpRequestException>(() => cliente.AcusarAlertaAsync("a1", Guid.NewGuid(), " "));
        Assert.Equal(HttpStatusCode.Unauthorized, ex401.StatusCode);

        var ex403 = await Assert.ThrowsAsync<ModuloExternoHttpException>(() => cliente.AcusarAlertaAsync("a1", Guid.NewGuid(), "jwt-ok"));
        Assert.Equal(HttpStatusCode.Forbidden, ex403.StatusCode);
    }

    // ---- Trabajo Social ----

    [Fact]
    public async Task TrabajoSocial_CasosLimiteDerechohabienciaDefuncionYConsultorios()
    {
        var p404 = Guid.NewGuid();
        var pVencido = Guid.NewGuid();
        var pOtro = Guid.NewGuid();

        var handler = new DelegatingHandlerPrueba((req, _) =>
        {
            if (req.RequestUri!.AbsolutePath.Contains(p404.ToString("D")))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            }

            if (req.RequestUri!.AbsolutePath.Contains(pVencido.ToString("D")))
            {
                return Task.FromResult(Json(HttpStatusCode.OK, """{"estatus":"NoVigente","tipo":"Beneficiario","motivo":"Baja"}"""));
            }

            if (req.RequestUri!.AbsolutePath.Contains(pOtro.ToString("D")))
            {
                return Task.FromResult(Json(HttpStatusCode.OK, """{"data":{"estado":"SinDerechohabiencia"}}"""));
            }

            return Task.FromResult(Json(HttpStatusCode.Created, """{"data":{"attributes":{}}}"""));
        });

        var (factory, gestor, repo, opciones) = CrearInfra(DepartamentoExterno.TrabajoSocial, "http://ts:5080", handler);
        var cliente = new TrabajoSocialClienteHttp(factory, gestor, repo, opciones, NullLogger<TrabajoSocialClienteHttp>.Instance);

        Assert.Equal(4, (await cliente.ObtenerConsultoriosDisponiblesAsync()).Count);
        Assert.Equal(EstadoDerechohabiencia.NoRegistrado, (await cliente.ValidarDerechohabienciaAsync(p404)).Estado);
        Assert.Equal(EstadoDerechohabiencia.Vencido, (await cliente.ValidarDerechohabienciaAsync(pVencido)).Estado);
        Assert.Equal(EstadoDerechohabiencia.NoRegistrado, (await cliente.ValidarDerechohabienciaAsync(pOtro)).Estado);

        var acuseDef = await cliente.EnviarNotificacionAsync(new SolicitudNotificacionTrabajoSocial(
            TipoNotificacionTrabajoSocial.Defuncion, pVencido, "URG-1", "Defunción", false, "Med"));
        Assert.StartsWith("TS-", acuseDef.FolioNotificacion);
        Assert.Contains("fechaDefuncion", handler.Peticiones.Single(p => p.Metodo == HttpMethod.Post).Cuerpo);

        Assert.Equal("RECHAZO_INGRESO", TrabajoSocialClienteHttp.MapearTipoAviso(TipoNotificacionTrabajoSocial.RechazoDerechohabiencia));
        Assert.Equal("PACIENTE_NO_IDENTIFICADO", TrabajoSocialClienteHttp.MapearTipoAviso(TipoNotificacionTrabajoSocial.PacienteNoIdentificado));
        Assert.Equal("SIN_RESPONSABLE", TrabajoSocialClienteHttp.MapearTipoAviso(TipoNotificacionTrabajoSocial.PacienteSinResponsable));
        Assert.Equal("PACIENTE_VULNERABLE", TrabajoSocialClienteHttp.MapearTipoAviso(TipoNotificacionTrabajoSocial.PacienteVulnerable));
        Assert.Equal("DEFUNCION", TrabajoSocialClienteHttp.MapearTipoAviso(TipoNotificacionTrabajoSocial.Defuncion));
        Assert.Equal("CASO_MEDICO_LEGAL", TrabajoSocialClienteHttp.MapearTipoAviso(TipoNotificacionTrabajoSocial.CasoMedicoLegal));
        Assert.Equal("RECHAZO_INGRESO", TrabajoSocialClienteHttp.MapearTipoAviso((TipoNotificacionTrabajoSocial)999));

        Assert.Equal(string.Empty, TrabajoSocialClienteHttp.AcortarMotivo("   "));
        Assert.Equal("Motivo breve", TrabajoSocialClienteHttp.AcortarMotivo("  Motivo breve  "));
        var motivoLargo = new string('A', 75);
        Assert.Equal(TrabajoSocialClienteHttp.MaxLongitudMotivo, TrabajoSocialClienteHttp.AcortarMotivo(motivoLargo).Length);
    }

    // ---- Expediente Clínico ----

    [Fact]
    public async Task ExpedienteClinico_CasosLimiteFicha404Resumen404AlergiasYSexo()
    {
        var p404 = Guid.NewGuid();
        var pProv = Guid.NewGuid();
        var pAb = Guid.NewGuid();

        var handler = new DelegatingHandlerPrueba((req, _) =>
        {
            var ruta = req.RequestUri!.AbsolutePath;
            if (ruta == $"/api/pacientes/{pProv:D}")
            {
                return Task.FromResult(Json(HttpStatusCode.OK, """{"data":{"attributes":{"nombre":"NO IDENTIFICADO"}}}"""));
            }

            if (ruta == $"/api/pacientes/{pAb:D}")
            {
                return Task.FromResult(Json(HttpStatusCode.OK, """{"data":{"attributes":{"nombre":"Luis","sexo":"M"}}}"""));
            }

            if (ruta == $"/api/pacientes/{pAb:D}/resumen-clinico")
            {
                return Task.FromResult(Json(HttpStatusCode.OK, """{"data":{"attributes":{"grupoSanguineo":"AB","rh":"NEGATIVO","alergias":[{"sustancia":"Látex"}]}}}"""));
            }

            if (req.Method == HttpMethod.Post && ruta == "/api/pacientes")
            {
                return Task.FromResult(Json(HttpStatusCode.Created, $"{{\"data\":{{\"attributes\":{{\"pacienteUuid\":\"{pProv:D}\"}}}}}}"));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        });

        var (factory, gestor, repo, opciones) = CrearInfra(DepartamentoExterno.ExpedienteClinico, "http://exp:5104", handler);
        var cliente = new ExpedienteClinicoClienteHttp(factory, gestor, repo, opciones, NullLogger<ExpedienteClinicoClienteHttp>.Instance);

        Assert.Null(await cliente.BuscarPacientePorUuidAsync(p404));

        var prov = await cliente.BuscarPacientePorUuidAsync(pProv);
        Assert.NotNull(prov);
        Assert.True(prov!.EsProvisional);
        Assert.Empty(await cliente.ObtenerAlergiasAsync(pProv));

        var ab = await cliente.BuscarPacientePorUuidAsync(pAb);
        Assert.Equal(GrupoSanguineo.AB, ab!.GrupoSanguineo);
        Assert.Equal(FactorRh.Negativo, ab.FactorRh);
        Assert.Equal(["Látex"], await cliente.ObtenerAlergiasAsync(pAb));

        await cliente.RegistrarPacienteProvisionalAsync(new SolicitudPacienteProvisional(
            "FOLIO-MUY-LARGO-1234567890123456789012345", "Desc", "Mujer", 30));
        Assert.Contains("URG-FOLIO-MUY-LARGO", handler.Peticiones[^1].Cuerpo);

        Assert.Equal("F", ExpedienteClinicoClienteHttp.NormalizarSexo("Femenino"));
        Assert.Equal("M", ExpedienteClinicoClienteHttp.NormalizarSexo("Hombre"));
        Assert.Null(ExpedienteClinicoClienteHttp.NormalizarSexo("Otro"));
        Assert.Null(ExpedienteClinicoClienteHttp.NormalizarSexo(" "));
    }

    // ---- Farmacia ----

    [Fact]
    public async Task Farmacia_CasosLimiteCatalogoViasFrecuenciaYEstados()
    {
        var handler = new DelegatingHandlerPrueba((req, _) =>
        {
            if (req.RequestUri!.PathAndQuery.Contains("INACTIVO"))
            {
                return Task.FromResult(Json(HttpStatusCode.OK, """{"data":{"attributes":[{"claveMedicamento":"INACTIVO","activo":false}]}}"""));
            }

            if (req.RequestUri!.PathAndQuery.Contains("DENOM"))
            {
                return Task.FromResult(Json(HttpStatusCode.OK, """{"data":{"attributes":[{"claveMedicamento":"DENOM","denominacionGenerica":"Ibuprofeno","activo":true}]}}"""));
            }

            if (req.Method == HttpMethod.Post && req.RequestUri!.AbsolutePath == "/api/recetas")
            {
                return Task.FromResult(Json(HttpStatusCode.Created, """{"data":{"attributes":{"folioReceta":"FAR-RECH","estado":"RECHAZADA","observacionesClinicas":["Sin stock"]}}}"""));
            }

            if (req.RequestUri!.AbsolutePath == "/api/recetas/FAR-RECH")
            {
                return Task.FromResult(Json(HttpStatusCode.OK, """{"data":{"attributes":{"folioReceta":"FAR-RECH","estado":"RECHAZADA","motivoRechazo":"Caducada"}}}"""));
            }

            if (req.RequestUri!.AbsolutePath == "/api/recetas/FAR-VAL")
            {
                return Task.FromResult(Json(HttpStatusCode.OK, """{"data":{"attributes":{"folioReceta":"FAR-VAL","estado":"EN_VALIDACION"}}}"""));
            }

            if (req.RequestUri!.AbsolutePath == "/api/recetas/FAR-OTRO")
            {
                return Task.FromResult(Json(HttpStatusCode.OK, """{"data":{"attributes":{"folioReceta":"FAR-OTRO","estado":"EN_PREPARACION"}}}"""));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        });

        var (factory, gestor, repo, opciones) = CrearInfra(DepartamentoExterno.Farmacia, "http://far:5109", handler);
        var cliente = new FarmaciaClienteHttp(factory, gestor, repo, opciones, NullLogger<FarmaciaClienteHttp>.Instance);

        Assert.Null(await cliente.BuscarEnCuadroBasicoAsync(" "));
        Assert.Null(await cliente.BuscarEnCuadroBasicoAsync("INACTIVO"));
        Assert.Equal("Ibuprofeno", (await cliente.BuscarEnCuadroBasicoAsync("DENOM"))!.Descripcion);

        var acuse = await cliente.EnviarRecetaAsync(new SolicitudMedicamento(
            Guid.NewGuid(), "URG-1", Guid.NewGuid(), null,
            [
                new PartidaSolicitudMedicamento("C1", "10mg", ViaAdministracion.Intravenosa, "cada 6h", 2),
                new PartidaSolicitudMedicamento("C2", "10mg", ViaAdministracion.Intramuscular, "PRN", 1),
                new PartidaSolicitudMedicamento("C3", "10mg", ViaAdministracion.Subcutanea, null!, 1),
                new PartidaSolicitudMedicamento("C4", "10mg", ViaAdministracion.Inhalada, "0h", 1),
                new PartidaSolicitudMedicamento("C5", "10mg", ViaAdministracion.Topica, "12", 1),
                new PartidaSolicitudMedicamento("C6", "10mg", ViaAdministracion.Sublingual, "8", 1),
                new PartidaSolicitudMedicamento("C7", "10mg", ViaAdministracion.Rectal, "24", 1)
            ], null));
        Assert.Equal("Sin stock", acuse.Mensaje);
        Assert.All(acuse.Partidas, p => Assert.Equal(0, p.Surtida));

        Assert.Null(await cliente.ConsultarRecetaAsync("FAR-404"));
        Assert.Null(await cliente.ConsultarEstadoAsync("FAR-404"));
        Assert.Equal(EstadoSolicitud.Rechazada, (await cliente.ConsultarEstadoAsync("FAR-RECH"))!.Estado);
        Assert.Equal(EstadoSolicitud.Pendiente, (await cliente.ConsultarEstadoAsync("FAR-VAL"))!.Estado);
        Assert.Equal(EstadoSolicitud.Aceptada, (await cliente.ConsultarEstadoAsync("FAR-OTRO"))!.Estado);
        Assert.Null(FarmaciaClienteHttp.ExtraerFrecuenciaHoras("PRN"));
        Assert.Null(FarmaciaClienteHttp.ExtraerFrecuenciaHoras(" "));
        Assert.Equal(6, FarmaciaClienteHttp.ExtraerFrecuenciaHoras("Cada 6 horas"));
    }

    // ---- Banco de Sangre ----

    [Fact]
    public async Task BancoDeSangre_CasosLimite503NotFoundEstadosYAdicionalesPorDefecto()
    {
        var handler = new DelegatingHandlerPrueba((req, _) =>
        {
            if (req.RequestUri!.AbsolutePath == "/api/v1/disponibilidad")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            }

            if (req.Method == HttpMethod.Post && req.RequestUri!.AbsolutePath == "/api/v1/solicitudes/BS-1/adicionales")
            {
                return Task.FromResult(Json(HttpStatusCode.Created, """{"estado":"cancelada"}"""));
            }

            if (req.RequestUri!.AbsolutePath == "/api/v1/solicitudes/BS-RECH")
            {
                return Task.FromResult(Json(HttpStatusCode.OK, """{"folio":"BS-RECH","estado":"rechazada","motivo":"Sin grupo"}"""));
            }

            if (req.RequestUri!.AbsolutePath == "/api/v1/solicitudes/BS-REV")
            {
                return Task.FromResult(Json(HttpStatusCode.OK, """{"folio":"BS-REV","estado":"en_revision"}"""));
            }

            if (req.RequestUri!.AbsolutePath == "/api/v1/solicitudes/BS-PREP")
            {
                return Task.FromResult(Json(HttpStatusCode.OK, """{"folio":"BS-PREP","estado":"preparada"}"""));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        });

        var (factory, gestor, repo, opciones) = CrearInfra(DepartamentoExterno.BancoDeSangre, "https://bs:7035", handler);
        var cliente = new BancoDeSangreClienteHttp(factory, gestor, repo, opciones, NullLogger<BancoDeSangreClienteHttp>.Instance);

        Assert.False(await cliente.ConsultarDisponibilidadAsync(ComponenteSanguineo.PlasmaFrescoCongelado, null, null));
        Assert.Null(await cliente.ConsultarSolicitudAsync("BS-404"));
        Assert.Null(await cliente.ConsultarEstadoAsync("BS-404"));

        Assert.Equal(EstadoSolicitud.Rechazada, (await cliente.ConsultarEstadoAsync("BS-RECH"))!.Estado);
        Assert.Equal(EstadoSolicitud.Pendiente, (await cliente.ConsultarEstadoAsync("BS-REV"))!.Estado);
        Assert.Equal(EstadoSolicitud.Aceptada, (await cliente.ConsultarEstadoAsync("BS-PREP"))!.Estado);

        var ad = await cliente.SolicitarAdicionalesAsync("BS-1", new AdicionalSangre(Guid.NewGuid(), 1));
        Assert.Equal("BS-1", ad.Folio);
        Assert.Equal("cancelada", ad.Estado);
    }

    // ---- ManejadorExcepcionesApiMiddleware ----

    [Theory]
    [InlineData(typeof(NoAutenticadoException), 401, "NO_AUTENTICADO")]
    [InlineData(typeof(AccesoDenegadoException), 403, "ACCESO_DENEGADO")]
    [InlineData(typeof(ValidacionNegocioException), 400, "VALIDACION_FOLIO")]
    [InlineData(typeof(InvalidOperationException), 500, "ERROR_INTERNO")]
    public async Task ManejadorExcepcionesApi_TraduceExcepcionesEnRutasApi(Type tipoExcepcion, int statusEsperado, string codigoEsperado)
    {
        Exception ex = tipoExcepcion.Name switch
        {
            nameof(NoAutenticadoException) => new NoAutenticadoException("Sin sesión"),
            nameof(AccesoDenegadoException) => new AccesoDenegadoException("Sin rol"),
            nameof(ValidacionNegocioException) => new ValidacionNegocioException(new Dictionary<string, string[]> { ["Folio"] = ["Requerido"] }),
            _ => new InvalidOperationException("Boom")
        };

        var middleware = new ManejadorExcepcionesApiMiddleware(_ => throw ex, NullLogger<ManejadorExcepcionesApiMiddleware>.Instance);
        var ctx = new DefaultHttpContext();
        ctx.Request.Path = "/api/urgencias/prueba";
        ctx.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(ctx);

        Assert.Equal(statusEsperado, ctx.Response.StatusCode);
        ctx.Response.Body.Position = 0;
        var cuerpo = await new StreamReader(ctx.Response.Body).ReadToEndAsync();
        Assert.Contains(codigoEsperado, cuerpo);
    }

    [Fact]
    public async Task ManejadorExcepcionesApi_RutaFueraDeApi_DejaPasarExcepcion()
    {
        var middleware = new ManejadorExcepcionesApiMiddleware(_ => throw new InvalidOperationException("Fuera de api"), NullLogger<ManejadorExcepcionesApiMiddleware>.Instance);
        var ctx = new DefaultHttpContext();
        ctx.Request.Path = "/Valoracion/Atender";

        await Assert.ThrowsAsync<InvalidOperationException>(() => middleware.InvokeAsync(ctx));
    }
}
