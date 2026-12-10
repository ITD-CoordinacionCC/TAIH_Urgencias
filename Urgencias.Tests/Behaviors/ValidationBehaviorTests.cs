using FluentValidation;
using Urgencias.Application.CasosUso.Consultorios.ConsultarConsultoriosDisponibles;
using Urgencias.Application.CasosUso.Recepcion.ValidarDerechohabiencia;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Behaviors;
using Urgencias.Application.Comun.Excepciones;
using Urgencias.Application.ModulosExternos.Contratos;
using Xunit;

namespace Urgencias.Tests.Behaviors;

public sealed class ValidationBehaviorTests
{
    [Theory]
    [InlineData("{ \"$ne\": null }")]
    [InlineData("Adultos $where 1==1")]
    [InlineData("$regex")]
    [InlineData("texto\0nulo")]
    public async Task Handle_DetectaOperadoresInyeccionNoSql_LanzaValidacionNegocioException(string entradaMaliciosa)
    {
        var validators = new IValidator<ConsultarConsultoriosDisponiblesQuery>[]
        {
            new ConsultarConsultoriosDisponiblesValidator()
        };

        var behavior = new ValidationBehavior<ConsultarConsultoriosDisponiblesQuery, Resultado<IReadOnlyList<ConsultorioDisponibleDto>>>(validators);

        var excepcion = await Assert.ThrowsAsync<ValidacionNegocioException>(() =>
            behavior.Handle(
                new ConsultarConsultoriosDisponiblesQuery(entradaMaliciosa),
                () => Task.FromResult(Resultado<IReadOnlyList<ConsultorioDisponibleDto>>.Ok([])),
                CancellationToken.None));

        Assert.Contains("Area", excepcion.Errores.Keys);
    }

    [Fact]
    public async Task Handle_PacienteUuidVacio_LanzaValidacionNegocioException()
    {
        var validators = new IValidator<ValidarDerechohabienciaCommand>[]
        {
            new ValidarDerechohabienciaValidator()
        };

        var behavior = new ValidationBehavior<ValidarDerechohabienciaCommand, Resultado<ValidarDerechohabienciaResponse>>(validators);

        var excepcion = await Assert.ThrowsAsync<ValidacionNegocioException>(() =>
            behavior.Handle(
                new ValidarDerechohabienciaCommand(Guid.Empty),
                () => Task.FromResult(Resultado<ValidarDerechohabienciaResponse>.Fallo("ERR", "ERR")),
                CancellationToken.None));

        Assert.Contains("PacienteUuid", excepcion.Errores.Keys);
    }

    [Fact]
    public async Task Handle_DatosValidos_PermiteContinuarAlHandler()
    {
        var validators = new IValidator<ConsultarConsultoriosDisponiblesQuery>[]
        {
            new ConsultarConsultoriosDisponiblesValidator()
        };

        var behavior = new ValidationBehavior<ConsultarConsultoriosDisponiblesQuery, Resultado<IReadOnlyList<ConsultorioDisponibleDto>>>(validators);

        var resultado = await behavior.Handle(
            new ConsultarConsultoriosDisponiblesQuery("Urgencias Adultos"),
            () => Task.FromResult(Resultado<IReadOnlyList<ConsultorioDisponibleDto>>.Ok([])),
            CancellationToken.None);

        Assert.True(resultado.Exito);
    }
}
