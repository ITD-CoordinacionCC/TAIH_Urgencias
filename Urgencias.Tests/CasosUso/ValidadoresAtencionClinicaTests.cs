using Urgencias.Application.CasosUso.Estabilizacion.RegistrarManiobraEstabilizacion;
using Urgencias.Application.CasosUso.Procedimientos.RegistrarProcedimiento;
using Urgencias.Application.CasosUso.Sangre.SolicitarSangreEstabilizacion;
using Urgencias.Application.CasosUso.Valoracion.RegistrarNotaInicial;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

/// <summary>Validadores de CU12, CU14, CU15 y CU17.</summary>
public sealed class ValidadoresAtencionClinicaTests
{
    [Fact]
    public void NotaInicialValidator_RechazaCamposObligatoriosVaciosYOperadorNoSql()
    {
        var validator = new RegistrarNotaInicialValidator();
        var cmd = new RegistrarNotaInicialCommand("URG-20261210-00000001", "", "", "texto con $where", "");

        var resultado = validator.Validate(cmd);

        Assert.False(resultado.IsValid);
        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(cmd.ResumenInterrogatorio));
        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(cmd.ExploracionFisica));
        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(cmd.PlanTratamiento));
        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(cmd.Pronostico));
    }

    [Fact]
    public void ManiobraValidator_FinAntesDelInicioOInicioFuturo_NoEsValido()
    {
        var validator = new RegistrarManiobraEstabilizacionValidator();
        var ahora = DateTimeOffset.UtcNow;

        var finAntes = new RegistrarManiobraEstabilizacionCommand(
            "URG-20261210-00000001", TipoManiobraEstabilizacion.Oxigenoterapia,
            ahora.AddMinutes(-5), ResultadoManiobra.Estabilizado, ahora.AddMinutes(-10));
        var inicioFuturo = new RegistrarManiobraEstabilizacionCommand(
            "URG-20261210-00000001", TipoManiobraEstabilizacion.Oxigenoterapia,
            ahora.AddHours(1), ResultadoManiobra.Estabilizado);
        var correcta = new RegistrarManiobraEstabilizacionCommand(
            "URG-20261210-00000001", TipoManiobraEstabilizacion.Oxigenoterapia,
            ahora.AddMinutes(-10), ResultadoManiobra.RespuestaParcial, ahora.AddMinutes(-5));

        Assert.False(validator.Validate(finAntes).IsValid);
        Assert.False(validator.Validate(inicioFuturo).IsValid);
        Assert.True(validator.Validate(correcta).IsValid);
    }

    [Fact]
    public void ProcedimientoValidator_TipoOtroSinDescripcion_NoEsValido()
    {
        var validator = new RegistrarProcedimientoValidator();

        Assert.False(validator.Validate(new RegistrarProcedimientoCommand("URG-20261210-00000001", TipoProcedimiento.Otro)).IsValid);
        Assert.True(validator.Validate(new RegistrarProcedimientoCommand(
            "URG-20261210-00000001", TipoProcedimiento.Otro, "Retiro de cuerpo extraño")).IsValid);
        Assert.True(validator.Validate(new RegistrarProcedimientoCommand("URG-20261210-00000001", TipoProcedimiento.Sutura)).IsValid);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    public void SolicitudSangreValidator_CantidadFueraDeRango_NoEsValida(int cantidad)
    {
        var validator = new SolicitarSangreEstabilizacionValidator();

        var resultado = validator.Validate(new SolicitarSangreEstabilizacionCommand(
            "URG-20261210-00000001", ComponenteSanguineo.Plaquetas, cantidad, PrioridadSangre.Normal));

        Assert.False(resultado.IsValid);
    }
}
