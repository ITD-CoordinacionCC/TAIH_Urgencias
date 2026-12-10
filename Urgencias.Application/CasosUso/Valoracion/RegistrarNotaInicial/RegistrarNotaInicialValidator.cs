using FluentValidation;
using Urgencias.Application.Comun.Validacion;

namespace Urgencias.Application.CasosUso.Valoracion.RegistrarNotaInicial;

public sealed class RegistrarNotaInicialValidator : AbstractValidator<RegistrarNotaInicialCommand>
{
    public RegistrarNotaInicialValidator()
    {
        RuleFor(c => c.Folio)
            .NotEmpty().WithMessage("El folio de ingreso es obligatorio.")
            .MaximumLength(50)
            .SinOperadoresNoSql();

        RuleFor(c => c.ResumenInterrogatorio)
            .NotEmpty().WithMessage("El resumen del interrogatorio es obligatorio.")
            .MaximumLength(2000)
            .SinOperadoresNoSql();

        RuleFor(c => c.ExploracionFisica)
            .NotEmpty().WithMessage("La exploración física es obligatoria.")
            .MaximumLength(2000)
            .SinOperadoresNoSql();

        RuleFor(c => c.PlanTratamiento)
            .NotEmpty().WithMessage("El plan de tratamiento es obligatorio.")
            .MaximumLength(2000)
            .SinOperadoresNoSql();

        RuleFor(c => c.Pronostico)
            .NotEmpty().WithMessage("El pronóstico es obligatorio.")
            .MaximumLength(500)
            .SinOperadoresNoSql();

        RuleFor(c => c.EstadoMental)
            .MaximumLength(500)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.EstadoMental));

        RuleFor(c => c.ResultadosEstudios)
            .MaximumLength(1000)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.ResultadosEstudios));
    }
}
