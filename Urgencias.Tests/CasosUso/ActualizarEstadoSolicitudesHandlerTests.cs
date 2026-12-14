using NSubstitute;
using Urgencias.Application.CasosUso.SolicitudesExternas.ActualizarEstadoSolicitudes;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

/// <summary>Pruebas de CU23: estado de las solicitudes externas de un folio.</summary>
public sealed class ActualizarEstadoSolicitudesHandlerTests
{
    private readonly IIngresoUrgenciasRepositorio _ingresos = Substitute.For<IIngresoUrgenciasRepositorio>();
    private readonly IRegistroClinicoRepositorio _registroClinico = Substitute.For<IRegistroClinicoRepositorio>();
    private readonly IRequisicionInsumosRepositorio _requisiciones = Substitute.For<IRequisicionInsumosRepositorio>();
    private readonly IBancoDeSangreCliente _banco = Substitute.For<IBancoDeSangreCliente>();
    private readonly IImagenologiaCliente _imagenologia = Substitute.For<IImagenologiaCliente>();
    private readonly IAlmacenCliente _almacen = Substitute.For<IAlmacenCliente>();
    private readonly IFarmaciaCliente _farmacia = Substitute.For<IFarmaciaCliente>();

    public ActualizarEstadoSolicitudesHandlerTests()
    {
        _banco.ConsultarSolicitudAsync("BS-1", Arg.Any<CancellationToken>())
            .Returns(new EstadoSolicitudSangreDto("BS-1", CodigosBancoSangre.EstadoEntregada, 2, null, null));
        _imagenologia.ConsultarSolicitudAsync("IMG-1", Arg.Any<CancellationToken>())
            .Returns(new EstadoEstudioImagenDto(
                "IMG-1", "TOMOGRAFIA", CodigosImagenologia.EstadoInformada, null, null, null,
                new InformeRadiologicoDto("Sin hallazgos agudos", "Sin fracturas", null, null, true)));
        _almacen.ConsultarSeguimientoAsync("ALM-1", Arg.Any<CancellationToken>())
            .Returns(new SeguimientoInsumosDto(
                "ALM-1", CodigosAlmacen.EstadoSurtida, [new SeguimientoPartidaDto("INS-GASA-10", 5, 5, 5, 5, 0, 0)], ["SAL-1"], null));
        _farmacia.ConsultarRecetaAsync("FAR-1", Arg.Any<CancellationToken>())
            .Returns(new AcuseRecetaFarmacia("FAR-1", CodigosFarmacia.EstadoListaParaRecoger, [], null));
    }

    private ActualizarEstadoSolicitudesHandler CrearHandler() =>
        new(_ingresos, _registroClinico, _requisiciones, _banco, _imagenologia, _almacen, _farmacia);

    private IngresoUrgencias CrearIngreso()
    {
        var ingreso = new IngresoUrgencias
        {
            Folio = "URG-20261211-80000005",
            PacienteUuid = Guid.NewGuid(),
            Estado = EstadoIngresoUrgencias.EnAtencion
        };

        ingreso.SolicitudesSangre.Add(new SolicitudSangreEstabilizacion
        {
            FolioBancoSangre = "BS-1",
            Componente = ComponenteSanguineo.Eritrocitos,
            Prioridad = PrioridadSangre.Urgente,
            Solicitadas = 2,
            EstadoBanco = CodigosBancoSangre.EstadoRecibida
        });
        ingreso.SolicitudesImagen.Add(new SolicitudEstudioImagenRegistro
        {
            FolioImagenologia = "IMG-1",
            Estudio = "TOMOGRAFIA",
            Prioridad = "URGENTE",
            EstadoImagenologia = CodigosImagenologia.EstadoSolicitada
        });
        ingreso.Recetas.Add(new RecetaUrgencias
        {
            FolioFarmacia = "FAR-1",
            EstadoFarmacia = CodigosFarmacia.EstadoParcialConVale,
            Partidas = [new PartidaReceta { ClaveCuadroBasico = "SIM-MED-003", Descripcion = "Ceftriaxona 1 g", Cantidad = 10 }],
            Surtido = [new PartidaSurtida { ClaveCuadroBasico = "SIM-MED-003", Solicitada = 10, Surtida = 4 }]
        });

        // Receta que Farmacia nunca recibió: solo se muestra (no se reintenta desde CU23).
        ingreso.Recetas.Add(new RecetaUrgencias
        {
            EstadoFarmacia = CodigosFarmacia.EstadoPendienteEnvio,
            Partidas = [new PartidaReceta { ClaveCuadroBasico = "SIM-MED-001", Descripcion = "Paracetamol 500 mg", Cantidad = 9 }]
        });

        _ingresos.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        _requisiciones.ListarPorFolioIngresoAsync(ingreso.Folio, Arg.Any<CancellationToken>())
            .Returns(new List<RequisicionInsumos>
            {
                new()
                {
                    FolioAlmacen = "ALM-1",
                    FolioIngreso = ingreso.Folio,
                    EstadoAlmacen = CodigosAlmacen.EstadoSolicitada,
                    Partidas = [new PartidaRequisicion { Clave = "INS-GASA-10", Nombre = "Gasa", Solicitada = 5, Pendiente = 5 }]
                }
            });

        return ingreso;
    }

    [Fact]
    public async Task Handle_TodosResponden_ActualizaYGuardaCadaSolicitud()
    {
        var ingreso = CrearIngreso();

        var resultado = await CrearHandler().Handle(
            new ActualizarEstadoSolicitudesCommand(ingreso.Folio), CancellationToken.None);

        Assert.True(resultado.Exito);
        var valor = resultado.Valor;
        Assert.NotNull(valor);
        Assert.Equal(5, valor.Solicitudes.Count);
        Assert.Equal(4, valor.Solicitudes.Count(s => s.Actualizada));

        var sangre = valor.Solicitudes.Single(s => s.Modulo == DepartamentoExterno.BancoDeSangre);
        Assert.Equal(EstadoSolicitud.Atendida, sangre.EstadoGeneral);

        var estudio = valor.Solicitudes.Single(s => s.Modulo == DepartamentoExterno.Imagenologia);
        Assert.Equal("Sin fracturas", estudio.Detalle);

        var pendiente = valor.Solicitudes.Single(s => s.PendienteEnvio);
        Assert.Equal(DepartamentoExterno.Farmacia, pendiente.Modulo);
        Assert.False(pendiente.Actualizada);
        Assert.Single(valor.Avisos);

        await _registroClinico.Received(1).ActualizarEstadoSolicitudSangreAsync(
            ingreso.Id, ingreso.SolicitudesSangre[0].Id, CodigosBancoSangre.EstadoEntregada, 2,
            Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
        await _registroClinico.Received(1).ActualizarEstadoSolicitudImagenAsync(
            ingreso.Id, ingreso.SolicitudesImagen[0].Id, "IMG-1", CodigosImagenologia.EstadoInformada, "Sin fracturas",
            Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
        await _requisiciones.Received(1).ActualizarSeguimientoAsync(
            Arg.Any<Guid>(), CodigosAlmacen.EstadoSurtida, Arg.Any<IReadOnlyList<PartidaRequisicion>>(),
            Arg.Any<IReadOnlyList<string>>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());

        // Farmacia no mandó partidas: se conserva lo surtido (4 de 10).
        await _registroClinico.Received(1).ActualizarEstadoRecetaAsync(
            ingreso.Id, ingreso.Recetas[0].Id, "FAR-1", CodigosFarmacia.EstadoListaParaRecoger, null,
            Arg.Is<IReadOnlyList<PartidaSurtida>>(s => s.Count == 1 && s[0].Surtida == 4),
            Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
        await _farmacia.Received(1).ConsultarRecetaAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_BancoNoResponde_ConservaElUltimoEstadoYSigueConLosDemas()
    {
        var ingreso = CrearIngreso();
        _banco.ConsultarSolicitudAsync("BS-1", Arg.Any<CancellationToken>())
            .Returns(Task.FromException<EstadoSolicitudSangreDto?>(new HttpRequestException("Banco caído")));

        var resultado = await CrearHandler().Handle(
            new ActualizarEstadoSolicitudesCommand(ingreso.Folio), CancellationToken.None);

        Assert.True(resultado.Exito);
        var valor = resultado.Valor;
        Assert.NotNull(valor);

        var sangre = valor.Solicitudes.Single(s => s.Modulo == DepartamentoExterno.BancoDeSangre);
        Assert.False(sangre.Actualizada);
        Assert.Equal(CodigosBancoSangre.EstadoRecibida, sangre.EstadoModulo);
        Assert.Contains(valor.Avisos, a => a.StartsWith("Banco de Sangre no respondió", StringComparison.Ordinal));

        await _registroClinico.DidNotReceiveWithAnyArgs().ActualizarEstadoSolicitudSangreAsync(
            Guid.Empty, Guid.Empty, default!, default, default, default);
        Assert.True(valor.Solicitudes.Single(s => s.Modulo == DepartamentoExterno.Imagenologia).Actualizada);
    }

    [Fact]
    public async Task Handle_FarmaciaNoReconoceElFolio_AvisaYNoGuarda()
    {
        var ingreso = CrearIngreso();
        _farmacia.ConsultarRecetaAsync("FAR-1", Arg.Any<CancellationToken>()).Returns((AcuseRecetaFarmacia?)null);

        var resultado = await CrearHandler().Handle(
            new ActualizarEstadoSolicitudesCommand(ingreso.Folio), CancellationToken.None);

        var valor = resultado.Valor;
        Assert.NotNull(valor);
        Assert.Contains(valor.Avisos, a => a.Contains("FAR-1", StringComparison.Ordinal));
        Assert.Equal(
            CodigosFarmacia.EstadoParcialConVale,
            valor.Solicitudes.Single(s => s.FolioExterno == "FAR-1").EstadoModulo);
        await _registroClinico.DidNotReceiveWithAnyArgs().ActualizarEstadoRecetaAsync(
            Guid.Empty, Guid.Empty, default, default!, default, default!, default, default);
    }

    [Fact]
    public async Task Handle_FolioInexistente_DevuelveFolioNoEncontrado()
    {
        _ingresos.ObtenerPorFolioAsync("URG-NO-EXISTE", Arg.Any<CancellationToken>()).Returns((IngresoUrgencias?)null);

        var resultado = await CrearHandler().Handle(
            new ActualizarEstadoSolicitudesCommand("URG-NO-EXISTE"), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("FOLIO_NO_ENCONTRADO", resultado.CodigoError);
    }

    [Theory]
    [InlineData(CodigosBancoSangre.EstadoPendienteEnvio, EstadoSolicitud.Pendiente)]
    [InlineData(CodigosBancoSangre.EstadoRecibida, EstadoSolicitud.Pendiente)]
    [InlineData(CodigosBancoSangre.EstadoEnRevision, EstadoSolicitud.Pendiente)]
    [InlineData(CodigosBancoSangre.EstadoRequiereCorreccion, EstadoSolicitud.Pendiente)]
    [InlineData(CodigosBancoSangre.EstadoEnAtencion, EstadoSolicitud.Aceptada)]
    [InlineData(CodigosBancoSangre.EstadoEntregada, EstadoSolicitud.Atendida)]
    [InlineData(CodigosBancoSangre.EstadoRechazada, EstadoSolicitud.Rechazada)]
    [InlineData(CodigosBancoSangre.EstadoCancelada, EstadoSolicitud.Rechazada)]
    public void CodigosBancoSangre_AEstadoGenerico(string estadoBanco, EstadoSolicitud esperado)
    {
        Assert.Equal(esperado, CodigosBancoSangre.AEstadoGenerico(estadoBanco));
    }

    // Misma traducción que el cliente HTTP de Farmacia (API real) más los estados del simulador.
    [Theory]
    [InlineData(CodigosFarmacia.EstadoRecibida, EstadoSolicitud.Pendiente)]
    [InlineData(CodigosFarmacia.EstadoEnValidacion, EstadoSolicitud.Pendiente)]
    [InlineData(CodigosFarmacia.EstadoPendienteEnvio, EstadoSolicitud.Pendiente)]
    [InlineData(CodigosFarmacia.EstadoEntregada, EstadoSolicitud.Atendida)]
    [InlineData(CodigosFarmacia.EstadoListaParaRecoger, EstadoSolicitud.Pendiente)]
    [InlineData(CodigosFarmacia.EstadoRechazada, EstadoSolicitud.Rechazada)]
    [InlineData(CodigosFarmacia.EstadoCancelada, EstadoSolicitud.Rechazada)]
    [InlineData(CodigosFarmacia.EstadoVencida, EstadoSolicitud.Rechazada)]
    [InlineData(CodigosFarmacia.EstadoParcialConVale, EstadoSolicitud.Pendiente)]
    [InlineData("entregada", EstadoSolicitud.Atendida)]
    public void CodigosFarmacia_AEstadoGenerico(string estadoFarmacia, EstadoSolicitud esperado)
    {
        Assert.Equal(esperado, CodigosFarmacia.AEstadoGenerico(estadoFarmacia));
    }

    [Theory]
    [InlineData(DepartamentoExterno.PisoHospitalario, "PH-RC-1", "SOLICITADA", false, "Traslado a Piso Hospitalario", EstadoSolicitud.Pendiente)]
    [InlineData(DepartamentoExterno.PisoHospitalario, "PH-RC-2", "ASIGNADA", false, "Traslado a Piso Hospitalario", EstadoSolicitud.Aceptada)]
    [InlineData(DepartamentoExterno.PisoHospitalario, "PH-RC-3", "INGRESADO", false, "Traslado a Piso Hospitalario", EstadoSolicitud.Atendida)]
    [InlineData(DepartamentoExterno.Quirofano, "QX-SOL-1", "PROGRAMADA", false, "Solicitud de cirugía en Quirófano", EstadoSolicitud.Aceptada)]
    [InlineData(DepartamentoExterno.Quirofano, "QX-SOL-2", "CANCELADA", false, "Solicitud de cirugía en Quirófano", EstadoSolicitud.Rechazada)]
    [InlineData(DepartamentoExterno.Quirofano, null, "PENDIENTE_ENVIO", true, "Solicitud de cirugía en Quirófano", EstadoSolicitud.Pendiente)]
    public async Task Handle_ConTrasladoSolicitado_LoIncluyeEnLasFilas(
        DepartamentoExterno destino,
        string? folioExterno,
        string estadoModulo,
        bool pendiente,
        string descripcionEsperada,
        EstadoSolicitud estadoEsperado)
    {
        var ingreso = new IngresoUrgencias
        {
            Folio = "URG-20261214-TRAS1",
            TrasladoSolicitado = new SolicitudTrasladoUrgencias
            {
                Destino = destino,
                ClaveOrigen = Guid.NewGuid(),
                FolioSolicitudExterna = folioExterno,
                Estado = estadoModulo,
                Pendiente = pendiente
            }
        };
        _ingresos.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        _requisiciones.ListarPorFolioIngresoAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns([]);

        var resultado = await CrearHandler().Handle(
            new ActualizarEstadoSolicitudesCommand(ingreso.Folio), CancellationToken.None);

        Assert.True(resultado.Exito);
        var fila = Assert.Single(resultado.Valor!.Solicitudes);
        Assert.Equal(destino, fila.Modulo);
        Assert.Equal(descripcionEsperada, fila.Descripcion);
        Assert.Equal(folioExterno, fila.FolioExterno);
        Assert.Equal(estadoEsperado, fila.EstadoGeneral);
        Assert.Equal(pendiente, fila.PendienteEnvio);
        Assert.Equal(!pendiente, fila.Actualizada);
    }
}
