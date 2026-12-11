using NSubstitute;
using Urgencias.Application.CasosUso.Medicamentos;
using Urgencias.Application.CasosUso.Medicamentos.ValidarAlergias;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

/// <summary>Pruebas de CU18: validar alergias.</summary>
public sealed class ValidarAlergiasHandlerTests
{
    private readonly IIngresoUrgenciasRepositorio _ingresos = Substitute.For<IIngresoUrgenciasRepositorio>();
    private readonly IExpedienteClinicoCliente _expediente = Substitute.For<IExpedienteClinicoCliente>();

    private ValidarAlergiasHandler CrearHandler() => new(_ingresos, _expediente);

    private IngresoUrgencias CrearIngreso()
    {
        var ingreso = new IngresoUrgencias
        {
            Folio = "URG-20261211-80000002",
            PacienteUuid = Guid.NewGuid(),
            Estado = EstadoIngresoUrgencias.EnAtencion
        };

        _ingresos.ObtenerPorFolioLecturaAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        return ingreso;
    }

    private void ConExpediente(Guid pacienteUuid, bool esProvisional, params string[] alergias) =>
        _expediente.BuscarPacientePorUuidAsync(pacienteUuid, Arg.Any<CancellationToken>())
            .Returns(new ExpedientePacienteDto(
                pacienteUuid, "Paciente de prueba", null, 40, "M", null, null, null, alergias, [], esProvisional));

    [Fact]
    public async Task Handle_AlergiaCoincide_LaRegresaComoCoincidencia()
    {
        var ingreso = CrearIngreso();
        ConExpediente(ingreso.PacienteUuid, false, "Penicilina", "Látex");

        var resultado = await CrearHandler().Handle(
            new ValidarAlergiasQuery(ingreso.Folio, "Bencilpenicilina procaínica"), CancellationToken.None);

        Assert.True(resultado.Exito);
        var valor = resultado.Valor;
        Assert.NotNull(valor);
        Assert.True(valor.Verificado);
        Assert.Equal(2, valor.Alergias.Count);
        Assert.Equal("Penicilina", Assert.Single(valor.Coincidencias));
        Assert.NotNull(valor.Aviso);
    }

    [Fact]
    public async Task Handle_SinCoincidencia_VerificadoSinAviso()
    {
        var ingreso = CrearIngreso();
        ConExpediente(ingreso.PacienteUuid, false, "Látex");

        var resultado = await CrearHandler().Handle(
            new ValidarAlergiasQuery(ingreso.Folio, "Paracetamol 500 mg"), CancellationToken.None);

        var valor = resultado.Valor;
        Assert.NotNull(valor);
        Assert.True(valor.Verificado);
        Assert.Empty(valor.Coincidencias);
        Assert.Null(valor.Aviso);
    }

    [Fact]
    public async Task Handle_ExpedienteNoResponde_NoVerificadoPeroSinError()
    {
        var ingreso = CrearIngreso();
        _expediente.BuscarPacientePorUuidAsync(ingreso.PacienteUuid, Arg.Any<CancellationToken>())
            .Returns(Task.FromException<ExpedientePacienteDto?>(new HttpRequestException("Expediente caído")));

        var resultado = await CrearHandler().Handle(
            new ValidarAlergiasQuery(ingreso.Folio, "Paracetamol"), CancellationToken.None);

        Assert.True(resultado.Exito);
        var valor = resultado.Valor;
        Assert.NotNull(valor);
        Assert.False(valor.Verificado);
        Assert.NotNull(valor.Aviso);
    }

    [Fact]
    public async Task Handle_PacienteProvisional_NoVerificado()
    {
        var ingreso = CrearIngreso();
        ConExpediente(ingreso.PacienteUuid, true);

        var resultado = await CrearHandler().Handle(
            new ValidarAlergiasQuery(ingreso.Folio, "Paracetamol"), CancellationToken.None);

        var valor = resultado.Valor;
        Assert.NotNull(valor);
        Assert.False(valor.Verificado);
    }

    [Fact]
    public async Task Handle_FolioInexistente_DevuelveFolioNoEncontrado()
    {
        _ingresos.ObtenerPorFolioLecturaAsync("URG-NO-EXISTE", Arg.Any<CancellationToken>()).Returns((IngresoUrgencias?)null);

        var resultado = await CrearHandler().Handle(
            new ValidarAlergiasQuery("URG-NO-EXISTE", "Paracetamol"), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("FOLIO_NO_ENCONTRADO", resultado.CodigoError);
    }

    [Fact]
    public void Comparador_AcentosPluralesYPalabrasComunes()
    {
        Assert.True(ComparadorAlergias.Coincide("alergia a la penicilina", "PENICILINA G"));
        Assert.True(ComparadorAlergias.Coincide("Sulfas", "Trimetoprima con sulfametoxazol"));
        Assert.True(ComparadorAlergias.Coincide("Ácido acetilsalicílico", "ACIDO ACETILSALICILICO 500 MG"));

        // "Ácido" solo no basta: es parte de muchos nombres.
        Assert.False(ComparadorAlergias.Coincide("Ácido acetilsalicílico", "Ácido fólico 5 mg"));

        // Limitación conocida: no reconoce familias de medicamentos.
        Assert.False(ComparadorAlergias.Coincide("AINEs", "Ketorolaco 30 mg/ml"));

        Assert.False(ComparadorAlergias.Coincide("Penicilina", null));
    }
}
