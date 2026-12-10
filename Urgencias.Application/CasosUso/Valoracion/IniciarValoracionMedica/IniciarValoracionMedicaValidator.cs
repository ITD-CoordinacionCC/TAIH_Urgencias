using FluentValidation;
using Urgencias.Application.Comun.Validacion;

namespace Urgencias.Application.CasosUso.Valoracion.IniciarValoracionMedica;

public sealed class IniciarValoracionMedicaValidator : AbstractValidator<IniciarValoracionMedicaCommand>
{
    public IniciarValoracionMedicaValidator()
    {
        RuleFor(c => c.Folio)
            .NotEmpty().WithMessage("El folio de ingreso es obligatorio.")
            .MaximumLength(50)
            .SinOperadoresNoSql();
    }
}