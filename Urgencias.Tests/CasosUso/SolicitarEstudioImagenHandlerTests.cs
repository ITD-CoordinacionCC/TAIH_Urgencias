using System.Net;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Urgencias.Application.CasosUso.Imagenologia.ConsultarEstudioImagen;
using Urgencias.Application.CasosUso.Imagenologia.SolicitarEstudioImagen;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

/// <summary>Pruebas de CU22: solicitar y consultar estudios de Imagenología.</summary>
public sealed class SolicitarEstudioImagenHandlerTests
{
    private static readonly Guid MedicoUuid = Guid.Parse("a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d");

    private readonly IIngresoUrgenciasRepositorio _ingresos = Substitute.For<IIngresoUrgenciasRepositorio>();
    private readonly IRegistroClinicoRepositorio _registroClinico = Substitute.For<IRegistroClinicoRepositorio>();
    private readonly IImagenologiaCliente _imagenologia = Substitute.For<IImagenologiaCliente>();
    private readonly IUsuarioActual _usuario = Substitute.For<IUsuarioActual>();

    public SolicitarEstudioImagenHandlerTests()
    {
        _usuario.UsuarioId.Returns("med-01");
        _usuario.PersonalUuid.Returns((Guid?)MedicoUuid);
        _registroClinico.AgregarSolicitudImagenAsync(
                Arg.Any<Guid>(), Arg.Any<SolicitudEstudioImagenRegistro>(), Arg.Any<CancellationToken>())
            .Returns(true);
    }

    private SolicitarEstudioImagenHandler CrearHandler() => new(_ingresos, _registroClinico, _imagenologia, _usuario);

    private IngresoUrgencias CrearIngreso(PrioridadTriage? triage = PrioridadTriage.Rojo)
    {
        var ingreso = new IngresoUrgencias
        {
            Folio = "URG-20261210-60000003",
            PacienteUuid = Guid.NewGuid(),
            PrioridadActual = triage,
            Estado = EstadoIngresoUrgencias.EnAtencion
        };

        _ingresos.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        return ingreso;
    }

    [Fact]
    public async Task Solicitar_SinPrioridad_UsaLaDelTriageYDevuelveElFolio()
    {
        var ingreso = CrearIngreso(PrioridadTriage.Rojo);
        _imagenologia.CrearSolicitudAsync(Arg.Any<SolicitudEstudioImagen>(), Arg.Any<CancellationToken>())
            .Returns(new AcuseSolicitudEstudio("IMG-2026-000001", CodigosImagenologia.EstadoSolicitada));

        var resultado = await CrearHandler().Handle(
            new SolicitarEstudioImagenCommand(ingreso.Folio, TipoEstudioImagen.RadiografiaPortatil, Indicaciones: "Sala de choque"),
            CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Equal("IMG-2026-000001", resultado.Valor!.FolioSolicitudImagenologia);
        Assert.Equal("RADIOGRAFIA_PORTATIL", resultado.Valor.Estudio);
        Assert.Equal("URGENTE", resultado.Valor.Prioridad);
        Assert.False(resultado.Valor.Pendiente);

        await _imagenologia.Received(1).CrearSolicitudAsync(
            Arg.Is<SolicitudEstudioImagen>(s =>
                s.FolioReferencia == ingreso.Folio &&
                s.PacienteUuid == ingreso.PacienteUuid &&
                s.MedicoSolicitanteUuid == MedicoUuid &&
                s.Prioridad == PrioridadEstudioImagen.Urgente &&
                s.Indicaciones == "Sala de choque" &&
                s.ClaveOrigen != Guid.Empty),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Solicitar_PrioridadExplicita_GanaSobreElTriage()
    {
        var ingreso = CrearIngreso(PrioridadTriage.Rojo);
        _imagenologia.CrearSolicitudAsync(Arg.Any<SolicitudEstudioImagen>(), Arg.Any<CancellationToken>())
            .Returns(new AcuseSolicitudEstudio("IMG-2026-000002", CodigosImagenologia.EstadoSolicitada));

        var resultado = await CrearHandler().Handle(
            new SolicitarEstudioImagenCommand(ingreso.Folio, TipoEstudioImagen.Ultrasonido, PrioridadEstudioImagen.Normal),
            CancellationToken.None);

        Assert.Equal("NORMAL", resultado.Valor!.Prioridad);
    }

    [Theory]
    [InlineData(PrioridadTriage.Rojo, PrioridadEstudioImagen.Urgente)]
    [InlineData(PrioridadTriage.Naranja, PrioridadEstudioImagen.Urgente)]
    [InlineData(PrioridadTriage.Amarillo, PrioridadEstudioImagen.Normal)]
    [InlineData(PrioridadTriage.Verde, PrioridadEstudioImagen.Normal)]
    [InlineData(PrioridadTriage.Azul, PrioridadEstudioImagen.Normal)]
    [InlineData(null, PrioridadEstudioImagen.Normal)]
    public void PrioridadDesdeTriage_RojoYNaranjaSonUrgentes(PrioridadTriage? triage, PrioridadEstudioImagen esperada)
    {
        Assert.Equal(esperada, SolicitarEstudioImagenHandler.PrioridadDesdeTriage(triage));
    }

    [Fact]
    public async Task Solicitar_ImagenologiaNoResponde_QuedaPendienteConLaMismaClave()
    {
        var ingreso = CrearIngreso();
        var clave = Guid.NewGuid();
        _imagenologia.CrearSolicitudAsync(Arg.Any<SolicitudEstudioImagen>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TimeoutException("sin respuesta"));

        var resultado = await CrearHandler().Handle(
            new SolicitarEstudioImagenCommand(ingreso.Folio, TipoEstudioImagen.Tomografia, ClaveOrigen: clave),
            CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.True(resultado.Valor!.Pendiente);
        Assert.Equal(clave, resultado.Valor.ClaveOrigen);
        Assert.Null(resultado.Valor.FolioSolicitudImagenologia);
        Assert.Equal(CodigosImagenologia.EstadoPendienteEnvio, resultado.Valor.Estado);

        // Quedó guardada en el ingreso, pendiente, para que CU23 la muestre.
        await _registroClinico.Received(1).AgregarSolicitudImagenAsync(
            ingreso.Id,
            Arg.Is<SolicitudEstudioImagenRegistro>(s =>
                s.Id == clave && s.EstadoImagenologia == CodigosImagenologia.EstadoPendienteEnvio),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Solicitar_ReintentoConLaMismaClave_NoDuplicaYGuardaElFolio()
    {
        var ingreso = CrearIngreso();
        var clave = Guid.NewGuid();
        ingreso.SolicitudesImagen.Add(new SolicitudEstudioImagenRegistro { Id = clave, Estudio = "TOMOGRAFIA" });
        _imagenologia.CrearSolicitudAsync(Arg.Any<SolicitudEstudioImagen>(), Arg.Any<CancellationToken>())
            .Returns(new AcuseSolicitudEstudio("IMG-2026-000003", CodigosImagenologia.EstadoSolicitada));

        var resultado = await CrearHandler().Handle(
            new SolicitarEstudioImagenCommand(ingreso.Folio, TipoEstudioImagen.Tomografia, ClaveOrigen: clave),
            CancellationToken.None);

        Assert.True(resultado.Exito);
        await _registroClinico.DidNotReceiveWithAnyArgs().AgregarSolicitudImagenAsync(Guid.Empty, default!, default);
        await _registroClinico.Received(1).ActualizarEstadoSolicitudImagenAsync(
            ingreso.Id, clave, "IMG-2026-000003", CodigosImagenologia.EstadoSolicitada, null,
            Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Solicitar_ImagenologiaRechaza_DevuelveRechazo()
    {
        var ingreso = CrearIngreso();
        _imagenologia.CrearSolicitudAsync(Arg.Any<SolicitudEstudioImagen>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("estudio no válido", null, HttpStatusCode.BadRequest));

        var resultado = await CrearHandler().Handle(
            new SolicitarEstudioImagenCommand(ingreso.Folio, TipoEstudioImagen.Resonancia),
            CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("IMAGENOLOGIA_RECHAZO_SOLICITUD", resultado.CodigoError);
    }

    [Fact]
    public async Task Solicitar_MedicoSinPersonalUuid_NoSeManda()
    {
        var ingreso = CrearIngreso();
        _usuario.PersonalUuid.Returns((Guid?)null);

        var resultado = await CrearHandler().Handle(
            new SolicitarEstudioImagenCommand(ingreso.Folio, TipoEstudioImagen.Radiografia),
            CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("MEDICO_SIN_IDENTIFICADOR", resultado.CodigoError);
        await _imagenologia.DidNotReceiveWithAnyArgs().CrearSolicitudAsync(default!, default);
    }

    [Fact]
    public async Task Solicitar_IngresoEgresado_DevuelveIngresoNoActivo()
    {
        var ingreso = CrearIngreso();
        ingreso.Estado = EstadoIngresoUrgencias.Egresado;

        var resultado = await CrearHandler().Handle(
            new SolicitarEstudioImagenCommand(ingreso.Folio, TipoEstudioImagen.Radiografia),
            CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("INGRESO_NO_ACTIVO", resultado.CodigoError);
    }

    [Fact]
    public async Task Consultar_FolioQueImagenologiaNoConoce_DevuelveEstudioNoEncontrado()
    {
        _imagenologia.ConsultarSolicitudAsync("IMG-NO-EXISTE", Arg.Any<CancellationToken>())
            .Returns((EstadoEstudioImagenDto?)null);

        var resultado = await new ConsultarEstudioImagenHandler(_imagenologia).Handle(
            new ConsultarEstudioImagenQuery("IMG-NO-EXISTE"), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("ESTUDIO_NO_ENCONTRADO", resultado.CodigoError);
    }

    [Fact]
    public void Validator_EstudioInvalidoUOperadorNoSql_NoPasa()
    {
        var validator = new SolicitarEstudioImagenValidator();

        Assert.False(validator.Validate(new SolicitarEstudioImagenCommand("URG-1", (TipoEstudioImagen)99)).IsValid);
        Assert.False(validator.Validate(new SolicitarEstudioImagenCommand("{\"$ne\":1}", TipoEstudioImagen.Radiografia)).IsValid);
        Assert.False(validator.Validate(new SolicitarEstudioImagenCommand(
            "URG-20261210-1", TipoEstudioImagen.Radiografia, (PrioridadEstudioImagen)3)).IsValid);
        Assert.True(validator.Validate(new SolicitarEstudioImagenCommand("URG-20261210-1", TipoEstudioImagen.Radiografia)).IsValid);
    }
}
