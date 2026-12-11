using FluentValidation;
using Urgencias.Application.Comun.Validacion;

namespace Urgencias.Application.CasosUso.Egreso.ConsultarReporteAtencion;

public sealed class ConsultarReporteAtencionValidator : AbstractValidator<ConsultarReporteAtencionQuery>
{
    public ConsultarReporteAtencionValidator()
    {
        RuleFor(q => q.Folio)
            .NotEmpty().WithMessage("El folio de ingreso es obligatorio.")
            .MaximumLength(50)
            .Matches("^[A-Za-z0-9-]+$").WithMessage("El folio solo puede contener letras, números y guiones.")
            .SinOperadoresNoSql();
    }
}
