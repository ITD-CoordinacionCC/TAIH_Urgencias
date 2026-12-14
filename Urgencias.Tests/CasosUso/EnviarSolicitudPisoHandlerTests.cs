using System.Net;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Urgencias.Application.CasosUso.Traslado.ConsultarSolicitudPiso;
using Urgencias.Application.CasosUso.Traslado.EnviarSolicitudPiso;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Urgencias.Infrastructure.ModulosExternos.Simulados;
using Xunit;

namespace Urgencias.Tests.CasosUso;

/// <summary>Pruebas de CU25 (Persona C): envío del paciente a Piso Hospitalario.</summary>
public sealed class EnviarSolicitudPisoHandlerTests
{
    private static readonly Guid MedicoUuid = Guid.Parse("a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d");
    private static readonly DateTimeOffset Base = new(2026, 12, 10, 18, 0, 0, TimeSpan.Zero);

    private readonly IIngresoUrgenciasRepositorio _repo = Substitute.For<IIngresoUrgenciasRepositorio>();
    private readonly IPisoHospitalarioCliente _piso = Substitute.For<IPisoHospitalarioCliente>();
    private readonly IUsuarioActual _usuario = Substitute.For<IUsuarioActual>();

    public EnviarSolicitudPisoHandlerTests()
    {
        _usuario.PersonalUuid.Returns(MedicoUuid);
    }

    private static RegistroDiagnostico Dx(string cie, TipoDiagnostico tipo, CertezaDiagnostico certeza, int minutos) => new()
    {
        CodigoCie10 = cie,
        DescripcionCie10 = $"Descripción {cie}",
        Tipo = tipo,
        Certeza = certeza,
        RegistradoPor = "medico",
        FechaRegistroUtc = Base.AddMinutes(minutos)
    };

    private static IngresoUrgencias CrearIngreso(string folio, bool conDiagnostico = true, int? edad = 60, bool? embarazo = false)
    {
        var ingreso = new IngresoUrgencias
        {
            Folio = folio,
            PacienteUuid = Guid.Parse("3f6c1a52-8d0e-4b7a-9c1d-2e5f7a8b9c01"),
            EdadPacienteAnios = edad,
            EstaEmbarazada = embarazo,
            Estado = EstadoIngresoUrgencias.EnAtencion
        };

        if (conDiagnostico)
        {
            ingreso.Diagnosticos.Add(Dx("J18.9", TipoDiagnostico.Principal, CertezaDiagnostico.Presuntivo, 0));
        }

        return ingreso;
    }

    private static EnviarSolicitudPisoCommand CrearComando(string folio) =>
        new(folio, ServicioDestinoPiso.Hospitalizacion, true, "Neumonía que requiere hospitalización");

    private EnviarSolicitudPisoHandler CrearHandler() => new(_repo, _piso, _usuario);

    private void ConIngreso(IngresoUrgencias ingreso) =>
        _repo.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);

    [Fact]
    public async Task Handle_IngresoConDiagnostico_EnviaDatosDelIngresoYDevuelveFolioDePiso()
    {
        var ingreso = CrearIngreso("URG-20261210-50000001");
        ConIngreso(ingreso);
        _piso.EnviarSolicitudIngresoAsync(Arg.Any<SolicitudIngresoPiso>(), Arg.Any<CancellationToken>())
            .Returns(new AcuseSolicitudIngresoPiso("PH-RC-2026-000012", "SOLICITADA", null));

        var resultado = await CrearHandler().Handle(CrearComando(ingreso.Folio), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Equal("PH-RC-2026-000012", resultado.Valor!.FolioSolicitudPiso);
        Assert.False(resultado.Valor.Pendiente);

        await _piso.Received(1).EnviarSolicitudIngresoAsync(
            Arg.Is<SolicitudIngresoPiso>(s =>
                s.FolioReferencia == ingreso.Folio &&
                s.PacienteUuid == ingreso.PacienteUuid &&
                s.MedicoSolicitanteUuid == MedicoUuid &&
                s.ServicioDestino == ServicioDestinoPiso.Hospitalizacion &&
                s.EsUrgente &&
                s.EdadPaciente == 60 &&
                s.PacienteEmbarazada == false &&
                s.Diagnosticos.Count == 1 &&
                s.Diagnosticos[0].CodigoCie10 == "J18.9" &&
                s.Diagnosticos[0].Tipo == "PRINCIPAL" &&
                s.Diagnosticos[0].Certeza == "PRESUNTIVO" &&
                s.ClaveOrigen != Guid.Empty),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ConSangreDeEstabilizacion_LaInformaAPiso()
    {
        var ingreso = CrearIngreso("URG-20261210-50000010");
        ingreso.SolicitudesSangre.Add(new SolicitudSangreEstabilizacion
        {
            FolioBancoSangre = "BS-2026-000201",
            Componente = ComponenteSanguineo.Plaquetas,
            Solicitadas = 2,
            Entregadas = 2,
            EstadoBanco = "entregada"
        });
        ConIngreso(ingreso);
        _piso.EnviarSolicitudIngresoAsync(Arg.Any<SolicitudIngresoPiso>(), Arg.Any<CancellationToken>())
            .Returns(new AcuseSolicitudIngresoPiso("PH-RC-2026-000020", "SOLICITADA", null));

        await CrearHandler().Handle(CrearComando(ingreso.Folio), CancellationToken.None);

        await _piso.Received(1).EnviarSolicitudIngresoAsync(
            Arg.Is<SolicitudIngresoPiso>(s =>
                s.SangreEstabilizacion.Count == 1 &&
                s.SangreEstabilizacion[0].Componente == "PLAQUETAS" &&
                s.SangreEstabilizacion[0].Pendientes == 0),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_FolioInexistente_DevuelveFolioNoEncontrado()
    {
        var resultado = await CrearHandler().Handle(CrearComando("URG-NO-EXISTE"), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("FOLIO_NO_ENCONTRADO", resultado.CodigoError);
        await _piso.DidNotReceiveWithAnyArgs().EnviarSolicitudIngresoAsync(default!, default);
    }

    [Fact]
    public async Task Handle_IngresoEgresado_DevuelveIngresoNoActivo()
    {
        var ingreso = CrearIngreso("URG-20261210-50000002");
        ingreso.Estado = EstadoIngresoUrgencias.Egresado;
        ConIngreso(ingreso);

        var resultado = await CrearHandler().Handle(CrearComando(ingreso.Folio), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("INGRESO_NO_ACTIVO", resultado.CodigoError);
    }

    [Fact]
    public async Task Handle_TokenSinPersonalUuid_DevuelveMedicoSinIdentificador()
    {
        var ingreso = CrearIngreso("URG-20261210-50000003");
        ConIngreso(ingreso);
        _usuario.PersonalUuid.Returns((Guid?)null);

        var resultado = await CrearHandler().Handle(CrearComando(ingreso.Folio), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("MEDICO_SIN_IDENTIFICADOR", resultado.CodigoError);
    }

    [Fact]
    public async Task Handle_SinDiagnostico_DevuelveSinDiagnosticoYNoLlamaAPiso()
    {
        var ingreso = CrearIngreso("URG-20261210-50000004", conDiagnostico: false);
        ConIngreso(ingreso);

        var resultado = await CrearHandler().Handle(CrearComando(ingreso.Folio), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("SIN_DIAGNOSTICO", resultado.CodigoError);
        await _piso.DidNotReceiveWithAnyArgs().EnviarSolicitudIngresoAsync(default!, default);
    }

    [Fact]
    public async Task Handle_PisoRechazaConError400_DevuelvePisoRechazoSolicitud()
    {
        var ingreso = CrearIngreso("URG-20261210-50000005");
        ConIngreso(ingreso);
        _piso.EnviarSolicitudIngresoAsync(Arg.Any<SolicitudIngresoPiso>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("servicio inválido", null, HttpStatusCode.BadRequest));

        var resultado = await CrearHandler().Handle(CrearComando(ingreso.Folio), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("PISO_RECHAZO_SOLICITUD", resultado.CodigoError);
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(null)]
    public async Task Handle_PisoNoResponde_QuedaPendienteSinPerderLaSolicitud(HttpStatusCode? status)
    {
        var ingreso = CrearIngreso("URG-20261210-50000006");
        ConIngreso(ingreso);
        _piso.EnviarSolicitudIngresoAsync(Arg.Any<SolicitudIngresoPiso>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("sin respuesta", null, status));

        var resultado = await CrearHandler().Handle(CrearComando(ingreso.Folio), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.True(resultado.Valor!.Pendiente);
        Assert.Equal(EnviarSolicitudPisoHandler.EstadoPendienteEnvio, resultado.Valor.Estado);
        Assert.NotEqual(Guid.Empty, resultado.Valor.ClaveOrigen);
    }

    [Fact]
    public async Task Handle_Timeout_QuedaPendiente()
    {
        var ingreso = CrearIngreso("URG-20261210-50000007");
        ConIngreso(ingreso);
        _piso.EnviarSolicitudIngresoAsync(Arg.Any<SolicitudIngresoPiso>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TaskCanceledException("timeout 5 s"));

        var resultado = await CrearHandler().Handle(CrearComando(ingreso.Folio), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.True(resultado.Valor!.Pendiente);
    }

    [Fact]
    public void ConvertirDiagnosticos_RespetaElPrincipalDelMedicoYQuitaRepetidos()
    {
        var registros = new[]
        {
            Dx("J18.9", TipoDiagnostico.Principal, CertezaDiagnostico.Presuntivo, 0),
            Dx("E11.9", TipoDiagnostico.Secundario, CertezaDiagnostico.Definitivo, 5),
            Dx("j18.9", TipoDiagnostico.Principal, CertezaDiagnostico.Definitivo, 10)
        };

        var lista = EnviarSolicitudPisoHandler.ConvertirDiagnosticos(registros);

        Assert.Equal(2, lista.Count);
        Assert.Equal("J18.9", lista[0].CodigoCie10);
        Assert.Equal("PRINCIPAL", lista[0].Tipo);
        Assert.Equal("DEFINITIVO", lista[0].Certeza);
        Assert.Equal("E11.9", lista[1].CodigoCie10);
        Assert.Equal("SECUNDARIO", lista[1].Tipo);
        Assert.Equal("DEFINITIVO", lista[1].Certeza);
    }

    [Fact]
    public void ConvertirDiagnosticos_SinPrincipalMarcado_ElMasRecienteEsPrincipalYSoloHayUno()
    {
        var registros = new[]
        {
            Dx("E11.9", TipoDiagnostico.Secundario, CertezaDiagnostico.Definitivo, 0),
            Dx("I10", TipoDiagnostico.Secundario, CertezaDiagnostico.Presuntivo, 5)
        };

        var lista = EnviarSolicitudPisoHandler.ConvertirDiagnosticos(registros);

        Assert.Equal("I10", lista[0].CodigoCie10);
        Assert.Equal("PRINCIPAL", lista[0].Tipo);
        Assert.Single(lista, d => d.Tipo == "PRINCIPAL");
    }

    [Fact]
    public void ConvertirDiagnosticos_DosMarcadosComoPrincipal_SoloSeMandaUnPrincipal()
    {
        var registros = new[]
        {
            Dx("J18.9", TipoDiagnostico.Principal, CertezaDiagnostico.Presuntivo, 0),
            Dx("A41.9", TipoDiagnostico.Principal, CertezaDiagnostico.Presuntivo, 5)
        };

        var lista = EnviarSolicitudPisoHandler.ConvertirDiagnosticos(registros);

        Assert.Equal("A41.9", lista[0].CodigoCie10);
        Assert.Single(lista, d => d.Tipo == "PRINCIPAL");
    }

    [Fact]
    public void Validator_MotivoVacioOServicioInvalido_NoPasa()
    {
        var validator = new EnviarSolicitudPisoValidator();

        Assert.False(validator.Validate(new EnviarSolicitudPisoCommand("URG-1", ServicioDestinoPiso.Hospitalizacion, false, "")).IsValid);
        Assert.False(validator.Validate(new EnviarSolicitudPisoCommand("URG-1", (ServicioDestinoPiso)99, false, "motivo")).IsValid);
        Assert.False(validator.Validate(new EnviarSolicitudPisoCommand("{\"$ne\":1}", ServicioDestinoPiso.Hospitalizacion, false, "motivo")).IsValid);
        Assert.True(validator.Validate(new EnviarSolicitudPisoCommand("URG-20261210-1", ServicioDestinoPiso.TerapiaIntensiva, true, "Choque séptico")).IsValid);
    }

    [Fact]
    public async Task Simulado_ReenvioConMismaClave_DevuelveMismoFolio()
    {
        var simulado = new PisoHospitalarioClienteSimulado();
        var solicitud = new SolicitudIngresoPiso(
            Guid.NewGuid(), "URG-20261210-50000008", Guid.NewGuid(), MedicoUuid,
            ServicioDestinoPiso.TerapiaIntensiva,
            [new DiagnosticoContrato("A41.9", "Sepsis", "PRINCIPAL", "PRESUNTIVO")],
            true, "Choque séptico", 45, null, []);

        var primero = await simulado.EnviarSolicitudIngresoAsync(solicitud);
        var segundo = await simulado.EnviarSolicitudIngresoAsync(solicitud);

        Assert.Equal(primero.FolioSolicitud, segundo.FolioSolicitud);
        Assert.StartsWith(PisoHospitalarioClienteSimulado.PrefijoFolio, primero.FolioSolicitud);
        Assert.True(primero.FolioSolicitud.Length <= 30);

        var estado = await simulado.ConsultarSolicitudAsync(primero.FolioSolicitud);
        Assert.NotNull(estado);
        Assert.Equal("SOLICITADA", estado!.Estado);
    }

    [Fact]
    public async Task Consultar_FolioDesconocido_DevuelveSolicitudPisoNoEncontrada()
    {
        var handler = new ConsultarSolicitudPisoHandler(new PisoHospitalarioClienteSimulado());

        var resultado = await handler.Handle(new ConsultarSolicitudPisoQuery("HOS-OTRO-1"), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("SOLICITUD_PISO_NO_ENCONTRADA", resultado.CodigoError);
    }

    [Fact]
    public async Task Consultar_PisoCaido_DevuelvePisoNoDisponible()
    {
        _piso.ConsultarSolicitudAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("caído"));
        var handler = new ConsultarSolicitudPisoHandler(_piso);

        var resultado = await handler.Handle(new ConsultarSolicitudPisoQuery("PH-RC-1"), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("PISO_NO_DISPONIBLE", resultado.CodigoError);
    }

    [Fact]
    public async Task Handle_ExitoOPendiente_GuardaTrasladoSolicitadoYBloqueaSegundoEnvioAPiso()
    {
        var ingreso = CrearIngreso("URG-20261210-50000030");
        ConIngreso(ingreso);
        _piso.EnviarSolicitudIngresoAsync(Arg.Any<SolicitudIngresoPiso>(), Arg.Any<CancellationToken>())
            .Returns(new AcuseSolicitudIngresoPiso("PH-RC-2026-000099", "SOLICITADA", null));

        var primero = await CrearHandler().Handle(CrearComando(ingreso.Folio), CancellationToken.None);
        var segundo = await CrearHandler().Handle(CrearComando(ingreso.Folio), CancellationToken.None);

        Assert.True(primero.Exito);
        Assert.NotNull(ingreso.TrasladoSolicitado);
        Assert.Equal(DepartamentoExterno.PisoHospitalario, ingreso.TrasladoSolicitado!.Destino);
        Assert.Equal("PH-RC-2026-000099", ingreso.TrasladoSolicitado.FolioSolicitudExterna);
        Assert.False(ingreso.TrasladoSolicitado.Pendiente);
        await _repo.Received(1).ActualizarAsync(ingreso, Arg.Any<CancellationToken>());

        Assert.False(segundo.Exito);
        Assert.Equal("TRASLADO_YA_SOLICITADO", segundo.CodigoError);
        Assert.Contains("PH-RC-2026-000099", segundo.MensajeError);
        await _piso.Received(1).EnviarSolicitudIngresoAsync(Arg.Any<SolicitudIngresoPiso>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("QX-SOL-2026-000077", false, "QX-SOL-2026-000077")]
    [InlineData(null, true, "pendiente de envío")]
    public async Task Handle_YaEnviadoAQuirofano_BloqueaEnvioAPiso(string? folioQx, bool pendiente, string textoEsperado)
    {
        var ingreso = CrearIngreso("URG-20261210-50000031");
        ingreso.TrasladoSolicitado = new SolicitudTrasladoUrgencias
        {
            Destino = DepartamentoExterno.Quirofano,
            ClaveOrigen = Guid.NewGuid(),
            FolioSolicitudExterna = folioQx,
            Estado = pendiente ? "PENDIENTE_ENVIO" : "SOLICITADA",
            Pendiente = pendiente
        };
        ConIngreso(ingreso);

        var resultado = await CrearHandler().Handle(CrearComando(ingreso.Folio), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("TRASLADO_YA_SOLICITADO", resultado.CodigoError);
        Assert.Contains("Quirófano", resultado.MensajeError);
        Assert.Contains(textoEsperado, resultado.MensajeError);
        await _piso.DidNotReceive().EnviarSolicitudIngresoAsync(Arg.Any<SolicitudIngresoPiso>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_PisoRechazaCon4xx_NoBloqueaReintento()
    {
        var ingreso = CrearIngreso("URG-20261210-50000032");
        ConIngreso(ingreso);
        _piso.EnviarSolicitudIngresoAsync(Arg.Any<SolicitudIngresoPiso>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("Datos inválidos", null, HttpStatusCode.BadRequest));

        var resultado = await CrearHandler().Handle(CrearComando(ingreso.Folio), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("PISO_RECHAZO_SOLICITUD", resultado.CodigoError);
        Assert.Null(ingreso.TrasladoSolicitado);
        await _repo.DidNotReceive().ActualizarAsync(Arg.Any<IngresoUrgencias>(), Arg.Any<CancellationToken>());
    }
}
