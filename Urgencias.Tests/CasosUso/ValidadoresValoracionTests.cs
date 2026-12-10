using Urgencias.Application.CasosUso.Valoracion.BuscarDiagnosticosCie10;
using Urgencias.Application.CasosUso.Valoracion.IniciarValoracionMedica;
using Urgencias.Application.CasosUso.Valoracion.RegistrarDiagnostico;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

public sealed class ValidadoresValoracionTests
{
    [Fact]
    public void IniciarValoracionValidator_RechazaFolioVacioYOperadorNoSql()
    {
        var validator = new IniciarValoracionMedicaValidator();

        Assert.False(validator.Validate(new IniciarValoracionMedicaCommand("")).IsValid);
        Assert.False(validator.Validate(new IniciarValoracionMedicaCommand("URG-$ne")).IsValid);
        Assert.True(validator.Validate(new IniciarValoracionMedicaCommand("URG-20261210-00000001")).IsValid);
    }

    [Fact]
    public void RegistrarDiagnosticoValidator_DetectaCodigoTipoYObservacionesInvalidos()
    {
        var validator = new RegistrarDiagnosticoValidator();

        var cmd = new RegistrarDiagnosticoCommand(
            "URG-$where",
            "INFARTO",
            (TipoDiagnostico)99,
            (CertezaDiagnostico)99,
            "texto con $regex");

        var resultado = validator.Validate(cmd);

        Assert.False(resultado.IsValid);
        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(cmd.Folio));
        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(cmd.CodigoCie10));
        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(cmd.Tipo));
        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(cmd.Certeza));
        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(cmd.Observaciones));
    }

    [Theory]
    [InlineData("I21.9")]
    [InlineData("i219")]
    [InlineData("K37")]
    public void RegistrarDiagnosticoValidator_AceptaCodigosConYSinPunto(string codigo)
    {
        var validator = new RegistrarDiagnosticoValidator();

        var resultado = validator.Validate(
            new RegistrarDiagnosticoCommand("URG-20261210-00000001", codigo, TipoDiagnostico.Principal, CertezaDiagnostico.Definitivo));

        Assert.True(resultado.IsValid);
    }

    [Theory]
    [InlineData("a")]
    [InlineData("{\"$ne\": 1}")]
    [InlineData("dolor<script>")]
    public void BuscarCie10Validator_RechazaTextosNoPermitidos(string texto)
    {
        var validator = new BuscarDiagnosticosCie10Validator();

        Assert.False(validator.Validate(new BuscarDiagnosticosCie10Query(texto)).IsValid);
    }

    [Theory]
    [InlineData("infarto")]
    [InlineData("I21")]
    [InlineData("dolor en el pecho")]
    public void BuscarCie10Validator_AceptaCodigosYPalabras(string texto)
    {
        var validator = new BuscarDiagnosticosCie10Validator();

        Assert.True(validator.Validate(new BuscarDiagnosticosCie10Query(texto)).IsValid);
    }

    [Fact]
    public void DiagnosticoCie10_NormalizaYDistingueCodigoDeTexto()
    {
        Assert.Equal("I219", DiagnosticoCie10.NormalizarCodigo(" i21.9 "));
        Assert.True(DiagnosticoCie10.TieneFormatoCodigo("K37"));
        Assert.False(DiagnosticoCie10.TieneFormatoCodigo("I2"));
        Assert.True(DiagnosticoCie10.PareceCodigo("I21"));
        Assert.False(DiagnosticoCie10.PareceCodigo("dolor"));
    }
}