using FluentValidation;
using Urgencias.Application.Comun.Validacion;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Recepcion.VincularPacienteNoIdentificado;

public sealed class VincularPacienteNoIdentificadoValidator
    : AbstractValidator<VincularPacienteNoIdentificadoCommand>
{
    public VincularPacienteNoIdentificadoValidator()
    {
        RuleFor(c => c.FolioProvisional)
            .NotEmpty().WithMessage("El folio provisional es obligatorio.")
            .MaximumLength(50)
            .SinOperadoresNoSql();

        RuleFor(c => c.PacienteUuidReal)
            .NotEmpty()
            .WithMessage("El UUID real del paciente es obligatorio.");

        RuleFor(c => c.TipoDerechohabiente)
            .IsInEnum()
            .NotEqual(TipoDerechohabiente.NoIdentificado)
            .WithMessage("Al vincular debe indicar Trabajador, Pensionado o Familiar.");

        RuleFor(c => c.ResponsableNombre)
            .MaximumLength(150)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.ResponsableNombre));

        RuleFor(c => c.ResponsableTelefono)
            .MaximumLength(30)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.ResponsableTelefono));

        RuleFor(c => c.ResponsableParentesco)
            .MaximumLength(60)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.ResponsableParentesco));
    }
}
