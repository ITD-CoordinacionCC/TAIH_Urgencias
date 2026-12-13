using Urgencias.Application.CasosUso.Imagenologia.SolicitarEstudioImagen;
using Urgencias.Application.CasosUso.Insumos.ConfirmarRecepcionInsumos;
using Urgencias.Application.CasosUso.Insumos.SolicitarInsumos;
using Urgencias.Application.CasosUso.Medicamentos.PrescribirMedicamento;
using Urgencias.Application.CasosUso.Procedimientos.RegistrarConsentimientoInformado;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

/// <summary>
/// Ramas de validadores de B que faltaban: identificadores de reintento (vacío o válido)
/// y claves o testigos que llegan nulos desde el JSON (el validador no debe tronar).
/// </summary>
public sealed class RamasValidadoresTests
{
    private const string Folio = "URG-20261213-00000901";

    // ---------- Identificadores de reintento ----------

    [Fact]
    public void SolicitarEstudioImagen_ClaveOrigenVaciaNoPasaYUnaValidaSi()
    {
        var validator = new SolicitarEstudioImagenValidator();

        var vacia = validator.Validate(new SolicitarEstudioImagenCommand(Folio, TipoEstudioImagen.Radiografia, ClaveOrigen: Guid.Empty));
        var valida = validator.Validate(new SolicitarEstudioImagenCommand(Folio, TipoEstudioImagen.Radiografia, ClaveOrigen: Guid.NewGuid()));

        Assert.Contains(vacia.Errors, e => e.PropertyName == nameof(SolicitarEstudioImagenCommand.ClaveOrigen));
        Assert.True(valida.IsValid);
    }

    [Fact]
    public void SolicitarInsumos_BorradorVacioNoPasaYUnoValidoSi()
    {
        var validator = new SolicitarInsumosValidator();
        PartidaSolicitudInsumo[] partidas = [new("INS-GASA-10", 2)];

        var vacio = validator.Validate(new SolicitarInsumosCommand(PrioridadInsumos.Normal, partidas, BorradorId: Guid.Empty));
        var valido = validator.Validate(new SolicitarInsumosCommand(PrioridadInsumos.Normal, partidas, BorradorId: Guid.NewGuid()));

        Assert.Contains(vacio.Errors, e => e.PropertyName == nameof(SolicitarInsumosCommand.BorradorId));
        Assert.True(valido.IsValid);
    }

    [Fact]
    public void PrescribirMedicamento_BorradorVacioNoPasaYUnoValidoSi()
    {
        var validator = new PrescribirMedicamentoValidator();
        PartidaPrescripcion[] partidas = [new("SIM-MED-001", "500 mg", ViaAdministracion.Oral, "cada 8 horas", 9)];

        var vacio = validator.Validate(new PrescribirMedicamentoCommand(Folio, partidas, BorradorId: Guid.Empty));
        var valido = validator.Validate(new PrescribirMedicamentoCommand(Folio, partidas, BorradorId: Guid.NewGuid()));

        Assert.Contains(vacio.Errors, e => e.PropertyName == nameof(PrescribirMedicamentoCommand.BorradorId));
        Assert.True(valido.IsValid);
    }

    // ---------- Datos nulos que pueden llegar desde el JSON ----------

    [Fact]
    public void SolicitarInsumos_ClaveNula_MarcaErrorSinTronar()
    {
        var resultado = new SolicitarInsumosValidator().Validate(
            new SolicitarInsumosCommand(PrioridadInsumos.Normal, [new PartidaSolicitudInsumo(null!, 2)]));

        Assert.Contains(resultado.Errors, e => e.PropertyName == "Partidas[0].Clave");
    }

    [Fact]
    public void PrescribirMedicamento_ClaveNula_MarcaErrorSinTronar()
    {
        var resultado = new PrescribirMedicamentoValidator().Validate(new PrescribirMedicamentoCommand(
            Folio, [new PartidaPrescripcion(null!, "500 mg", ViaAdministracion.Oral, "cada 8 horas", 9)]));

        Assert.Contains(resultado.Errors, e => e.PropertyName == "Partidas[0].ClaveCuadroBasico");
    }

    [Fact]
    public void ConfirmarRecepcion_ClaveNula_MarcaErrorSinTronar()
    {
        var resultado = new ConfirmarRecepcionInsumosValidator().Validate(
            new ConfirmarRecepcionInsumosCommand("ALM-0901", "SAL-0901", [new PartidaAceptadaInsumo(null!, 1)]));

        Assert.Contains(resultado.Errors, e => e.PropertyName == "Partidas[0].Clave");
    }

    [Fact]
    public void Consentimiento_TestigosNulos_MarcaAmbosSinTronar()
    {
        var command = new RegistrarConsentimientoInformadoCommand(
            Folio, "SUTURA", "Sutura de herida", "Riesgos y beneficios explicados", true,
            OtorganteConsentimiento.Paciente, "Paciente de prueba", null!, null!, true, true);

        var resultado = new RegistrarConsentimientoInformadoValidator().Validate(command);

        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(command.Testigo1));
        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(command.Testigo2));
    }
}
