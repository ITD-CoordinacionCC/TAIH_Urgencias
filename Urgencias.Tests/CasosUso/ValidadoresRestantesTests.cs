using Urgencias.Application.CasosUso.Recepcion.VincularPacienteNoIdentificado;
using Urgencias.Application.CasosUso.Triage.AsignarPacienteAConsultorio;
using Urgencias.Application.CasosUso.Triage.ClasificarPrioridad;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

public sealed class ValidadoresRestantesTests
{
    [Fact]
    public void VincularValidator_DetectaUuidVacioTipoNoIdentificadoYOperadorNoSql()
    {
        var validator = new VincularPacienteNoIdentificadoValidator();

        var cmd = new VincularPacienteNoIdentificadoCommand(
            "PROV-$ne",
            Guid.Empty,
            TipoDerechohabiente.NoIdentificado,
            ResponsableNombre: "Juan $where");

        var resultado = validator.Validate(cmd);

        Assert.False(resultado.IsValid);
        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(cmd.FolioProvisional));
        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(cmd.PacienteUuidReal));
        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(cmd.TipoDerechohabiente));
        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(cmd.ResponsableNombre));
    }

    [Fact]
    public void ClasificarValidator_DetectaJustificacionVaciaYOperadorNoSql()
    {
        var validator = new ClasificarPrioridadValidator();

        var cmd = new ClasificarPrioridadCommand("URG-$regex", PrioridadTriage.Rojo, "");
        var resultado = validator.Validate(cmd);

        Assert.False(resultado.IsValid);
        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(cmd.Folio));
        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(cmd.Justificacion));
    }

    [Fact]
    public void AsignarConsultorioValidator_DetectaFolioVacioYConsultorioConNoSql()
    {
        var validator = new AsignarPacienteAConsultorioValidator();

        var cmd = new AsignarPacienteAConsultorioCommand("", "CONS-$gt");
        var resultado = validator.Validate(cmd);

        Assert.False(resultado.IsValid);
        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(cmd.Folio));
        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(cmd.ConsultorioIdPreferido));
    }
}
