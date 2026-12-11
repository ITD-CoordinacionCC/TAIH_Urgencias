using FluentValidation;
using Urgencias.Application.Comun.Validacion;

namespace Urgencias.Application.CasosUso.Atencion.RegistrarNotaEvolucion;

public sealed class RegistrarNotaEvolucionValidator : AbstractValidator<RegistrarNotaEvolucionCommand>
{
    public RegistrarNotaEvolucionValidator()
    {
        RuleFor(c => c.Folio)
            .NotEmpty().WithMessage("El folio de ingreso es obligatorio.")
            .MaximumLength(50)
            .SinOperadoresNoSql();

        RuleFor(c => c.Evolucion)
            .NotEmpty().WithMessage("Describe la evolución del paciente.")
            .MaximumLength(2000)
            .SinOperadoresNoSql();

        RuleFor(c => c.PlanTratamiento)
            .NotEmpty().WithMessage("El plan de tratamiento e indicaciones es obligatorio.")
            .MaximumLength(2000)
            .SinOperadoresNoSql();

        RuleFor(c => c.Pronostico)
            .NotEmpty().WithMessage("El pronóstico es obligatorio.")
            .MaximumLength(500)
            .SinOperadoresNoSql();

        RuleFor(c => c.ResultadosEstudios)
            .MaximumLength(1000)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.ResultadosEstudios));
    }
}
