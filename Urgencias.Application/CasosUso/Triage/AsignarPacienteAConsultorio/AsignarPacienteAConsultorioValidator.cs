using FluentValidation;
using Urgencias.Application.Comun.Validacion;

namespace Urgencias.Application.CasosUso.Triage.AsignarPacienteAConsultorio;

public sealed class AsignarPacienteAConsultorioValidator : AbstractValidator<AsignarPacienteAConsultorioCommand>
{
    public AsignarPacienteAConsultorioValidator()
    {
        RuleFor(c => c.Folio)
            .NotEmpty().WithMessage("El folio de ingreso es obligatorio.")
            .MaximumLength(50)
            .SinOperadoresNoSql();

        RuleFor(c => c.ConsultorioIdPreferido)
            .MaximumLength(50)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.ConsultorioIdPreferido));
    }
}
