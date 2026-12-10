using FluentValidation;
using Urgencias.Application.Comun.Validacion;

namespace Urgencias.Application.CasosUso.Triage.ClasificarPrioridad;

public sealed class ClasificarPrioridadValidator : AbstractValidator<ClasificarPrioridadCommand>
{
    public ClasificarPrioridadValidator()
    {
        RuleFor(c => c.Folio)
            .NotEmpty().WithMessage("El folio de ingreso es obligatorio.")
            .MaximumLength(50)
            .SinOperadoresNoSql();

        RuleFor(c => c.Prioridad)
            .IsInEnum()
            .WithMessage("El nivel de prioridad debe pertenecer al catálogo (Rojo, Naranja, Amarillo, Verde o Azul).");

        RuleFor(c => c.Justificacion)
            .NotEmpty().WithMessage("La justificación clínica de la clasificación es obligatoria.")
            .MaximumLength(500)
            .SinOperadoresNoSql();
    }
}
