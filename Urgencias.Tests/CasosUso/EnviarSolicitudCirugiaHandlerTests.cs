using System.Net;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Urgencias.Application.CasosUso.Traslado.ConsultarSolicitudCirugia;
using Urgencias.Application.CasosUso.Traslado.EnviarSolicitudCirugia;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Urgencias.Infrastructure.ModulosExternos.Simulados;
using Xunit;

namespace Urgencias.Tests.CasosUso;

/// <summary>Pruebas de CU24 (Persona C): solicitud de cirugía a Quirófano.</summary>
public sealed class EnviarSolicitudCirugiaHandlerTests
{
    private static readonly Guid MedicoUuid = Guid.Parse("a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d");

    private readonly IIngresoUrgenciasRepositorio _repo = Substitute.For<IIngresoUrgenciasRepositorio>();
    private readonly IQuirofanoCliente _quirofano = Substitute.For<IQuirofanoCliente>();
    private readonly IUsuarioActual _usuario = Substitute.For<IUsuarioActual>();

    public EnviarSolicitudCirugiaHandlerTests()
    {
        _usuario.PersonalUuid.Returns(MedicoUuid);
    }

    private static IngresoUrgencias CrearIngreso(string folio, int? edad = 34, bool? embarazo = false) => new()
    {
        Folio = folio,
        PacienteUuid = Guid.Parse("3f6c1a52-8d0e-4b7a-9c1d-2e5f7a8b9c01"),
        EdadPacienteAnios = edad,
        EstaEmbarazada = embarazo,
        Estado = EstadoIngresoUrgencias.EnAtencion
    };

    private static EnviarSolicitudCirugiaCommand CrearComando(string folio, bool requiereSangre = false) => new(
        folio, "PRC-001", "Apendicitis aguda", "k35.8", TipoCirugia.Urgente,
        requiereSangre, requiereSangre ? "ERITROCITOS" : null, requiereSangre ? 2 : null);

    private EnviarSolicitudCirugiaHandler CrearHandler() => new(_repo, _quirofano, _usuario);

    [Fact]
    public async Task Handle_IngresoActivo_EnviaConDatosDelIngresoYDevuelveFolioDeQuirofano()
    {
        var ingreso = CrearIngreso("URG-20261210-30000001");
        _repo.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        _quirofano.EnviarSolicitudCirugiaAsync(Arg.Any<SolicitudCirugia>(), Arg.Any<CancellationToken>())
            .Returns(new AcuseSolicitudCirugia("QX-SOL-2026-000045", "SOLICITADA", null, []));

        var resultado = await CrearHandler().Handle(CrearComando(ingreso.Folio, requiereSangre: true), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Equal("QX-SOL-2026-000045", resultado.Valor!.FolioSolicitudQuirofano);
        Assert.False(resultado.Valor.Pendiente);

        await _quirofano.Received(1).EnviarSolicitudCirugiaAsync(
            Arg.Is<SolicitudCirugia>(s =>
                s.FolioReferencia == ingreso.Folio &&
                s.PacienteUuid == ingreso.PacienteUuid &&
                s.MedicoSolicitanteUuid == MedicoUuid &&
                s.Cie10 == "K35.8" &&
                s.EdadPaciente == 34 &&
                s.PacienteEmbarazada == false &&
                s.RequiereSangre &&
                s.UnidadesSangre == 2 &&
                s.ClaveOrigen != Guid.Empty),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_EdadYEmbarazoDesconocidos_SeMandanEnNull()
    {
        var ingreso = CrearIngreso("URG-20261210-30000002", edad: null, embarazo: null);
        _repo.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        _quirofano.EnviarSolicitudCirugiaAsync(Arg.Any<SolicitudCirugia>(), Arg.Any<CancellationToken>())
            .Returns(new AcuseSolicitudCirugia("QX-SOL-2026-000046", "SOLICITADA", null, []));

        await CrearHandler().Handle(CrearComando(ingreso.Folio), CancellationToken.None);

        await _quirofano.Received(1).EnviarSolicitudCirugiaAsync(
            Arg.Is<SolicitudCirugia>(s => s.EdadPaciente == null && s.PacienteEmbarazada == null &&
                                          s.ComponenteSangre == null && s.UnidadesSangre == null),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ConSangreDeEstabilizacion_LaInformaAQuirofanoSinPendientesDeEnvioNiRechazadasVacias()
    {
        var ingreso = CrearIngreso("URG-20261210-30000010");
        ingreso.SolicitudesSangre.AddRange(
        [
            // Entregada en parte: va, con 1 pendiente.
            new SolicitudSangreEstabilizacion
            {
                FolioBancoSangre = "BS-2026-000101",
                Componente = ComponenteSanguineo.Eritrocitos,
                Solicitadas = 3,
                Entregadas = 2,
                EstadoBanco = "en_atencion",
                FechaSolicitudUtc = new DateTimeOffset(2026, 12, 10, 18, 0, 0, TimeSpan.Zero)
            },
            // Aún sin folio (PENDIENTE_ENVIO): Banco no la conoce, no va.
            new SolicitudSangreEstabilizacion
            {
                Componente = ComponenteSanguineo.Plaquetas,
                Solicitadas = 2
            },
            // Rechazada sin nada entregado: no aporta, no va.
            new SolicitudSangreEstabilizacion
            {
                FolioBancoSangre = "BS-2026-000102",
                Componente = ComponenteSanguineo.PlasmaFrescoCongelado,
                Solicitadas = 2,
                EstadoBanco = "rechazada"
            }
        ]);
        _repo.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        _quirofano.EnviarSolicitudCirugiaAsync(Arg.Any<SolicitudCirugia>(), Arg.Any<CancellationToken>())
            .Returns(new AcuseSolicitudCirugia("QX-SOL-2026-000050", "SOLICITADA", null, []));

        await CrearHandler().Handle(CrearComando(ingreso.Folio), CancellationToken.None);

        await _quirofano.Received(1).EnviarSolicitudCirugiaAsync(
            Arg.Is<SolicitudCirugia>(s =>
                s.SangreEstabilizacion.Count == 1 &&
                s.SangreEstabilizacion[0].FolioBancoSangre == "BS-2026-000101" &&
                s.SangreEstabilizacion[0].Componente == "ERITROCITOS" &&
                s.SangreEstabilizacion[0].Solicitadas == 3 &&
                s.SangreEstabilizacion[0].Entregadas == 2 &&
                s.SangreEstabilizacion[0].Pendientes == 1),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_FolioInexistente_DevuelveFolioNoEncontrado()
    {
        _repo.ObtenerPorFolioAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((IngresoUrgencias?)null);

        var resultado = await CrearHandler().Handle(CrearComando("URG-NO-EXISTE"), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("FOLIO_NO_ENCONTRADO", resultado.CodigoError);
        await _quirofano.DidNotReceiveWithAnyArgs().EnviarSolicitudCirugiaAsync(default!, default);
    }

    [Fact]
    public async Task Handle_IngresoEgresado_RechazaSolicitud()
    {
        var ingreso = CrearIngreso("URG-20261210-30000003");
        ingreso.Estado = EstadoIngresoUrgencias.Egresado;
        _repo.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);

        var resultado = await CrearHandler().Handle(CrearComando(ingreso.Folio), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("INGRESO_NO_ACTIVO", resultado.CodigoError);
    }

    [Fact]
    public async Task Handle_TokenSinPersonalUuid_RechazaPorqueQuirofanoNecesitaAlMedico()
    {
        var ingreso = CrearIngreso("URG-20261210-30000004");
        _repo.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        _usuario.PersonalUuid.Returns((Guid?)null);

        var resultado = await CrearHandler().Handle(CrearComando(ingreso.Folio), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("MEDICO_SIN_IDENTIFICADOR", resultado.CodigoError);
    }

    [Fact]
    public async Task Handle_QuirofanoNoResponde_QuedaPendienteYElCasoDeUsoNoFalla()
    {
        var ingreso = CrearIngreso("URG-20261210-30000005");
        _repo.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        _quirofano.EnviarSolicitudCirugiaAsync(Arg.Any<SolicitudCirugia>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TimeoutException("Sin respuesta en 5 s"));

        var resultado = await CrearHandler().Handle(CrearComando(ingreso.Folio), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.True(resultado.Valor!.Pendiente);
        Assert.Null(resultado.Valor.FolioSolicitudQuirofano);
        Assert.Equal(EnviarSolicitudCirugiaHandler.EstadoPendienteEnvio, resultado.Valor.Estado);
    }

    [Fact]
    public async Task Handle_QuirofanoRechazaDatos400_DevuelveErrorPropio()
    {
        var ingreso = CrearIngreso("URG-20261210-30000006");
        _repo.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        _quirofano.EnviarSolicitudCirugiaAsync(Arg.Any<SolicitudCirugia>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("Procedimiento inválido", null, HttpStatusCode.BadRequest));

        var resultado = await CrearHandler().Handle(CrearComando(ingreso.Folio), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("QUIROFANO_RECHAZO_SOLICITUD", resultado.CodigoError);
    }

    [Theory]
    [InlineData(true, null, 2)]
    [InlineData(true, "ERITROCITOS", null)]
    [InlineData(true, "ERITROCITOS_INVENTADO", 2)]
    [InlineData(false, "ERITROCITOS", 2)]
    public void Validador_SangreIncongruente_EsInvalido(bool requiere, string? componente, int? unidades)
    {
        var comando = new EnviarSolicitudCirugiaCommand(
            "URG-1", "PRC-001", "Apendicitis aguda", "K35.8", TipoCirugia.Urgente, requiere, componente, unidades);

        var resultado = new EnviarSolicitudCirugiaValidator().Validate(comando);

        Assert.False(resultado.IsValid);
    }

    [Theory]
    [InlineData("K35")]
    [InlineData("K35.8")]
    [InlineData("S72.001")]
    public void Validador_Cie10Valido_EsValido(string cie10)
    {
        var comando = new EnviarSolicitudCirugiaCommand(
            "URG-1", "PRC-001", "Diagnóstico", cie10, TipoCirugia.Emergencia, false, null, null);

        Assert.True(new EnviarSolicitudCirugiaValidator().Validate(comando).IsValid);
    }

    [Theory]
    [InlineData("{\"$ne\": null}")]
    [InlineData("K35.8; DROP")]
    public void Validador_Cie10ConInyeccion_EsInvalido(string cie10)
    {
        var comando = new EnviarSolicitudCirugiaCommand(
            "URG-1", "PRC-001", "Diagnóstico", cie10, TipoCirugia.Urgente, false, null, null);

        Assert.False(new EnviarSolicitudCirugiaValidator().Validate(comando).IsValid);
    }

    [Fact]
    public async Task ClienteSimulado_ReenvioConMismaClaveOrigen_DevuelveElMismoFolio()
    {
        var simulado = new QuirofanoClienteSimulado();
        var solicitud = new SolicitudCirugia(
            Guid.NewGuid(), "URG-1", Guid.NewGuid(), MedicoUuid, "PRC-001", "Apendicitis", "K35.8",
            TipoCirugia.Urgente, null, null, false, null, null, []);

        var primero = await simulado.EnviarSolicitudCirugiaAsync(solicitud);
        var reenvio = await simulado.EnviarSolicitudCirugiaAsync(solicitud);

        Assert.Equal(primero.FolioSolicitud, reenvio.FolioSolicitud);
        Assert.Equal("SOLICITADA", (await simulado.ConsultarSolicitudAsync(primero.FolioSolicitud))!.Estado);
    }

    [Fact]
    public async Task ClienteSimulado_SangreSinUnidades_Responde400ComoElContrato()
    {
        var simulado = new QuirofanoClienteSimulado();
        var solicitud = new SolicitudCirugia(
            Guid.NewGuid(), "URG-1", Guid.NewGuid(), MedicoUuid, "PRC-001", "Apendicitis", "K35.8",
            TipoCirugia.Urgente, 30, false, true, "ERITROCITOS", null, []);

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => simulado.EnviarSolicitudCirugiaAsync(solicitud));
        Assert.Equal(HttpStatusCode.BadRequest, ex.StatusCode);
    }

    [Fact]
    public async Task ConsultarSolicitud_FolioDesconocido_DevuelveNoEncontrada()
    {
        var handler = new ConsultarSolicitudCirugiaHandler(new QuirofanoClienteSimulado());

        var resultado = await handler.Handle(new ConsultarSolicitudCirugiaQuery("QX-SOL-2026-999999"), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("SOLICITUD_QUIROFANO_NO_ENCONTRADA", resultado.CodigoError);
    }

    [Fact]
    public async Task ConsultarSolicitud_QuirofanoCaido_DevuelveNoDisponible()
    {
        _quirofano.ConsultarSolicitudAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("Connection refused"));
        var handler = new ConsultarSolicitudCirugiaHandler(_quirofano);

        var resultado = await handler.Handle(new ConsultarSolicitudCirugiaQuery("QX-SOL-2026-000045"), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("QUIROFANO_NO_DISPONIBLE", resultado.CodigoError);
    }

    [Fact]
    public async Task Handle_Exito_GuardaTrasladoSolicitadoYBloqueaSegundoEnvioAQuirofano()
    {
        var ingreso = CrearIngreso("URG-20261210-30000030");
        _repo.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        _quirofano.EnviarSolicitudCirugiaAsync(Arg.Any<SolicitudCirugia>(), Arg.Any<CancellationToken>())
            .Returns(new AcuseSolicitudCirugia("QX-SOL-2026-000088", "SOLICITADA", null, []));

        var primero = await CrearHandler().Handle(CrearComando(ingreso.Folio), CancellationToken.None);
        var segundo = await CrearHandler().Handle(CrearComando(ingreso.Folio), CancellationToken.None);

        Assert.True(primero.Exito);
        Assert.NotNull(ingreso.TrasladoSolicitado);
        Assert.Equal(DepartamentoExterno.Quirofano, ingreso.TrasladoSolicitado!.Destino);
        Assert.Equal("QX-SOL-2026-000088", ingreso.TrasladoSolicitado.FolioSolicitudExterna);
        Assert.False(ingreso.TrasladoSolicitado.Pendiente);
        await _repo.Received(1).ActualizarAsync(ingreso, Arg.Any<CancellationToken>());

        Assert.False(segundo.Exito);
        Assert.Equal("TRASLADO_YA_SOLICITADO", segundo.CodigoError);
        Assert.Contains("QX-SOL-2026-000088", segundo.MensajeError);
        await _quirofano.Received(1).EnviarSolicitudCirugiaAsync(Arg.Any<SolicitudCirugia>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("PH-RC-2026-000055", false, "PH-RC-2026-000055")]
    [InlineData(null, true, "pendiente de envío")]
    public async Task Handle_YaEnviadoAPiso_BloqueaEnvioAQuirofano(string? folioPiso, bool pendiente, string textoEsperado)
    {
        var ingreso = CrearIngreso("URG-20261210-30000031");
        ingreso.TrasladoSolicitado = new SolicitudTrasladoUrgencias
        {
            Destino = DepartamentoExterno.PisoHospitalario,
            ClaveOrigen = Guid.NewGuid(),
            FolioSolicitudExterna = folioPiso,
            Estado = pendiente ? "PENDIENTE_ENVIO" : "SOLICITADA",
            Pendiente = pendiente
        };
        _repo.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);

        var resultado = await CrearHandler().Handle(CrearComando(ingreso.Folio), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("TRASLADO_YA_SOLICITADO", resultado.CodigoError);
        Assert.Contains("Piso Hospitalario", resultado.MensajeError);
        Assert.Contains(textoEsperado, resultado.MensajeError);
        await _quirofano.DidNotReceive().EnviarSolicitudCirugiaAsync(Arg.Any<SolicitudCirugia>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_QuirofanoRechazaCon4xx_NoBloqueaReintento()
    {
        var ingreso = CrearIngreso("URG-20261210-30000032");
        _repo.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        _quirofano.EnviarSolicitudCirugiaAsync(Arg.Any<SolicitudCirugia>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("Procedimiento inválido", null, HttpStatusCode.UnprocessableEntity));

        var resultado = await CrearHandler().Handle(CrearComando(ingreso.Folio), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("QUIROFANO_RECHAZO_SOLICITUD", resultado.CodigoError);
        Assert.Null(ingreso.TrasladoSolicitado);
        await _repo.DidNotReceive().ActualizarAsync(Arg.Any<IngresoUrgencias>(), Arg.Any<CancellationToken>());
    }
}
