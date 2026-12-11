using Urgencias.Application.CasosUso.Imagenologia.ConsultarEstudioImagen;
using Urgencias.Application.CasosUso.Insumos.ActualizarSeguimientoInsumos;
using Urgencias.Application.CasosUso.Insumos.ConfirmarRecepcionInsumos;
using Urgencias.Application.CasosUso.Medicamentos.ValidarAlergias;
using Urgencias.Application.CasosUso.Sangre.ActualizarSolicitudSangre;
using Urgencias.Application.CasosUso.Sangre.ConsultarDisponibilidadSangre;
using Urgencias.Application.CasosUso.Sangre.SolicitarAdicionalesSangre;
using Urgencias.Application.CasosUso.SolicitudesExternas.ActualizarEstadoSolicitudes;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

/// <summary>
/// Validadores de consultas y seguimiento con módulos externos (Imagenología, Almacén, Banco de Sangre, Farmacia).
/// </summary>
public sealed class ValidadoresConsultasYSeguimientoTests
{
    private const string Folio = "URG-20261211-00000001";
    private const string FolioBanco = "BS-20261211-0001";
    private const string FolioAlmacen = "ALM-20261211-0001";
    private const string FolioSalida = "SAL-20261211-0001";
    private static readonly string TextoDe51 = new('A', 51);

    [Theory]
    [InlineData("", false)]
    [InlineData("IMG-$ne", false)]
    [InlineData("IMG-20261211-0001", true)]
    public void ConsultarEstudioImagenValidator_ValidaElFolio(string folio, bool esValido)
    {
        var validator = new ConsultarEstudioImagenValidator();

        Assert.Equal(esValido, validator.Validate(new ConsultarEstudioImagenQuery(folio)).IsValid);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("ALM-$gt", false)]
    [InlineData(FolioAlmacen, true)]
    public void ActualizarSeguimientoInsumosValidator_ValidaElFolio(string folio, bool esValido)
    {
        var validator = new ActualizarSeguimientoInsumosValidator();

        Assert.Equal(esValido, validator.Validate(new ActualizarSeguimientoInsumosCommand(folio)).IsValid);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("URG-$where", false)]
    [InlineData(Folio, true)]
    public void ActualizarEstadoSolicitudesValidator_ValidaElFolio(string folio, bool esValido)
    {
        var validator = new ActualizarEstadoSolicitudesValidator();

        Assert.Equal(esValido, validator.Validate(new ActualizarEstadoSolicitudesCommand(folio)).IsValid);
    }

    [Fact]
    public void ValidadoresDeFolio_RechazanMasDe50Caracteres()
    {
        Assert.False(new ConsultarEstudioImagenValidator().Validate(new ConsultarEstudioImagenQuery(TextoDe51)).IsValid);
        Assert.False(new ActualizarSeguimientoInsumosValidator().Validate(new ActualizarSeguimientoInsumosCommand(TextoDe51)).IsValid);
        Assert.False(new ActualizarEstadoSolicitudesValidator().Validate(new ActualizarEstadoSolicitudesCommand(TextoDe51)).IsValid);
    }

    [Fact]
    public void ConsultarDisponibilidadSangreValidator_AceptaFolioYComponenteValidos()
    {
        var validator = new ConsultarDisponibilidadSangreValidator();

        Assert.True(validator.Validate(new ConsultarDisponibilidadSangreQuery(Folio, ComponenteSanguineo.Plaquetas)).IsValid);
    }

    [Fact]
    public void ConsultarDisponibilidadSangreValidator_RechazaFolioVacioYComponenteFueraDeCatalogo()
    {
        var validator = new ConsultarDisponibilidadSangreValidator();
        var query = new ConsultarDisponibilidadSangreQuery("", (ComponenteSanguineo)99);

        var resultado = validator.Validate(query);

        Assert.False(resultado.IsValid);
        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(query.Folio));
        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(query.Componente));
    }

    [Fact]
    public void ValidarAlergiasValidator_AceptaFolioYMedicamento()
    {
        var validator = new ValidarAlergiasValidator();

        Assert.True(validator.Validate(new ValidarAlergiasQuery(Folio, "Ketorolaco")).IsValid);
    }

    [Fact]
    public void ValidarAlergiasValidator_RechazaMedicamentoVacioLargoOConOperador()
    {
        var validator = new ValidarAlergiasValidator();

        Assert.False(validator.Validate(new ValidarAlergiasQuery(Folio, "")).IsValid);
        Assert.False(validator.Validate(new ValidarAlergiasQuery(Folio, new string('K', 151))).IsValid);
        Assert.False(validator.Validate(new ValidarAlergiasQuery(Folio, "{\"$regex\": \".*\"}")).IsValid);
        Assert.False(validator.Validate(new ValidarAlergiasQuery("", "Ketorolaco")).IsValid);
    }

    [Fact]
    public void ActualizarSolicitudSangreValidator_AceptaAmbosFolios()
    {
        var validator = new ActualizarSolicitudSangreValidator();

        Assert.True(validator.Validate(new ActualizarSolicitudSangreCommand(Folio, FolioBanco)).IsValid);
    }

    [Fact]
    public void ActualizarSolicitudSangreValidator_RechazaFolioBancoVacioYFolioConOperador()
    {
        var validator = new ActualizarSolicitudSangreValidator();
        var command = new ActualizarSolicitudSangreCommand("URG-$ne", "");

        var resultado = validator.Validate(command);

        Assert.False(resultado.IsValid);
        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(command.Folio));
        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(command.FolioBancoSangre));
    }

    [Fact]
    public void SolicitarAdicionalesSangreValidator_AceptaConYSinUid()
    {
        var validator = new SolicitarAdicionalesSangreValidator();

        Assert.True(validator.Validate(new SolicitarAdicionalesSangreCommand(Folio, FolioBanco, 2)).IsValid);
        Assert.True(validator.Validate(new SolicitarAdicionalesSangreCommand(Folio, FolioBanco, 2, Guid.NewGuid())).IsValid);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    public void SolicitarAdicionalesSangreValidator_RechazaCantidadFueraDeRango(int cantidad)
    {
        var validator = new SolicitarAdicionalesSangreValidator();
        var command = new SolicitarAdicionalesSangreCommand(Folio, FolioBanco, cantidad);

        var resultado = validator.Validate(command);

        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(command.Cantidad));
    }

    [Fact]
    public void SolicitarAdicionalesSangreValidator_RechazaUidVacioYFolioBancoVacio()
    {
        var validator = new SolicitarAdicionalesSangreValidator();
        var command = new SolicitarAdicionalesSangreCommand(Folio, "", 1, Guid.Empty);

        var resultado = validator.Validate(command);

        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(command.UidAdicional));
        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(command.FolioBancoSangre));
    }

    [Fact]
    public void ConfirmarRecepcionInsumosValidator_AceptaRecepcionCompleta()
    {
        var validator = new ConfirmarRecepcionInsumosValidator();
        var command = new ConfirmarRecepcionInsumosCommand(
            FolioAlmacen, FolioSalida,
            [new PartidaAceptadaInsumo("GASA-01", 5), new PartidaAceptadaInsumo("SUT-30", 0)],
            "Llegó completo");

        Assert.True(validator.Validate(command).IsValid);
    }

    [Fact]
    public void ConfirmarRecepcionInsumosValidator_IgnoraObservacionesEnBlanco()
    {
        var validator = new ConfirmarRecepcionInsumosValidator();
        var command = new ConfirmarRecepcionInsumosCommand(
            FolioAlmacen, FolioSalida, [new PartidaAceptadaInsumo("GASA-01", 5)], "   ");

        Assert.True(validator.Validate(command).IsValid);
    }

    [Fact]
    public void ConfirmarRecepcionInsumosValidator_RechazaSinPartidasYFoliosVacios()
    {
        var validator = new ConfirmarRecepcionInsumosValidator();
        var command = new ConfirmarRecepcionInsumosCommand("", "", []);

        var resultado = validator.Validate(command);

        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(command.FolioAlmacen));
        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(command.FolioSalida));
        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(command.Partidas));
    }

    [Fact]
    public void ConfirmarRecepcionInsumosValidator_RechazaMasPartidasDeLasPermitidas()
    {
        var validator = new ConfirmarRecepcionInsumosValidator();
        var partidas = Enumerable.Range(1, 21).Select(i => new PartidaAceptadaInsumo($"INS-{i:00}", 1)).ToList();
        var command = new ConfirmarRecepcionInsumosCommand(FolioAlmacen, FolioSalida, partidas);

        var resultado = validator.Validate(command);

        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(command.Partidas));
    }

    [Fact]
    public void ConfirmarRecepcionInsumosValidator_RechazaInsumoRepetido()
    {
        var validator = new ConfirmarRecepcionInsumosValidator();
        var command = new ConfirmarRecepcionInsumosCommand(
            FolioAlmacen, FolioSalida, [new PartidaAceptadaInsumo("gasa-01", 2), new PartidaAceptadaInsumo(" GASA-01 ", 3)]);

        var resultado = validator.Validate(command);

        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(command.Partidas));
    }

    [Fact]
    public void ConfirmarRecepcionInsumosValidator_RechazaPartidaInvalidaYObservacionConOperador()
    {
        var validator = new ConfirmarRecepcionInsumosValidator();
        var command = new ConfirmarRecepcionInsumosCommand(
            FolioAlmacen, FolioSalida,
            [new PartidaAceptadaInsumo("", 1), new PartidaAceptadaInsumo("GASA-01", 101)],
            "nota con $where");

        var resultado = validator.Validate(command);

        Assert.Contains(resultado.Errors, e => e.PropertyName == "Partidas[0].Clave");
        Assert.Contains(resultado.Errors, e => e.PropertyName == "Partidas[1].CantidadAceptada");
        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(command.Observaciones));
    }
}
