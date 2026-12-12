using NSubstitute;
using Urgencias.Application.CasosUso.Egreso.ReenviarReporteAtencion;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

/// <summary>CU29 (Persona C): casos en que no se puede reenviar el reporte, y formato de hora local para Expediente.</summary>
public sealed class ReenvioYHoraMexicoTests
{
    private readonly IIngresoUrgenciasRepositorio _ingresos = Substitute.For<IIngresoUrgenciasRepositorio>();
    private readonly IExpedienteReportesCliente _expediente = Substitute.For<IExpedienteReportesCliente>();

    private ReenviarReporteAtencionHandler Handler() =>
        new(_ingresos, Substitute.For<IRegistroClinicoRepositorio>(), _expediente);

    [Fact]
    public async Task Reenviar_FolioInexistente()
    {
        _ingresos.ObtenerPorFolioAsync("URG-X", Arg.Any<CancellationToken>()).Returns((IngresoUrgencias?)null);

        var r = await Handler().Handle(new ReenviarReporteAtencionCommand("  URG-X "), CancellationToken.None);

        Assert.Equal("FOLIO_NO_ENCONTRADO", r.CodigoError);
    }

    [Fact]
    public async Task Reenviar_IngresoSinEgreso()
    {
        _ingresos.ObtenerPorFolioAsync("URG-A", Arg.Any<CancellationToken>()).Returns(new IngresoUrgencias { Folio = "URG-A" });

        var r = await Handler().Handle(new ReenviarReporteAtencionCommand("URG-A"), CancellationToken.None);

        Assert.Equal("INGRESO_NO_EGRESADO", r.CodigoError);
    }

    [Theory]
    [InlineData("EXP-2026-7", "EXP-2026-7")]
    [InlineData(null, "sin folio")]
    public async Task Reenviar_YaEnviado_NoLoDuplica(string? folioExpediente, string textoEsperado)
    {
        _ingresos.ObtenerPorFolioAsync("URG-E", Arg.Any<CancellationToken>()).Returns(new IngresoUrgencias
        {
            Folio = "URG-E",
            Egreso = new EgresoUrgencias
            {
                Tipo = TipoEgreso.AltaDomicilio,
                EstadoEnvioReporte = EgresoUrgencias.EnvioEnviado,
                FolioDocumentoExpediente = folioExpediente
            }
        });

        var r = await Handler().Handle(new ReenviarReporteAtencionCommand("URG-E"), CancellationToken.None);

        Assert.Equal("REPORTE_YA_ENVIADO", r.CodigoError);
        Assert.Contains(textoEsperado, r.MensajeError);
        await _expediente.DidNotReceiveWithAnyArgs().EnviarDocumentoClinicoAsync(default!, default);
    }

    [Fact]
    public void HoraMexico_ConvierteUtcAHoraLocalSinZona()
    {
        Assert.Equal("2026-12-12T10:05:00", HoraMexico.Formatear(new DateTimeOffset(2026, 12, 12, 16, 5, 0, TimeSpan.Zero)));
        Assert.Equal("2026-12-12T10:05:00", HoraMexico.Formatear((DateTimeOffset?)new DateTimeOffset(2026, 12, 12, 16, 5, 0, TimeSpan.Zero)));
        Assert.Null(HoraMexico.Formatear((DateTimeOffset?)null));
    }
}
