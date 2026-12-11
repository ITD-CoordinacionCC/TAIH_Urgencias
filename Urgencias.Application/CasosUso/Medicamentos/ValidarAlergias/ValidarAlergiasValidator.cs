using FluentValidation;
using Urgencias.Application.Comun.Validacion;

namespace Urgencias.Application.CasosUso.Medicamentos.ValidarAlergias;

public sealed class ValidarAlergiasValidator : AbstractValidator<ValidarAlergiasQuery>
{
    public ValidarAlergiasValidator()
    {
        RuleFor(q => q.Folio)
            .NotEmpty().WithMessage("El folio de ingreso es obligatorio.")
            .MaximumLength(50)
            .SinOperadoresNoSql();

        RuleFor(q => q.Medicamento)
            .NotEmpty().WithMessage("El nombre del medicamento es obligatorio.")
            .MaximumLength(150)
            .SinOperadoresNoSql();
    }
}
