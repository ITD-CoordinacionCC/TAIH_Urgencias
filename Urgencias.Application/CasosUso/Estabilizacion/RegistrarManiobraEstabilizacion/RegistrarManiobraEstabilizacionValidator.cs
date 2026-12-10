using FluentValidation;
using Urgencias.Application.Comun.Validacion;

namespace Urgencias.Application.CasosUso.Estabilizacion.RegistrarManiobraEstabilizacion;

public sealed class RegistrarManiobraEstabilizacionValidator : AbstractValidator<RegistrarManiobraEstabilizacionCommand>
{
    /// <summary>Margen por diferencias de reloj entre equipos.</summary>
    private static readonly TimeSpan ToleranciaReloj = TimeSpan.FromMinutes(5);

    public RegistrarManiobraEstabilizacionValidator()
    {
        RuleFor(c => c.Folio)
            .NotEmpty().WithMessage("El folio de ingreso es obligatorio.")
            .MaximumLength(50)
            .SinOperadoresNoSql();

        RuleFor(c => c.Tipo)
            .IsInEnum().WithMessage("El tipo de maniobra no es válido.");

        RuleFor(c => c.Resultado)
            .IsInEnum().WithMessage("El resultado de la maniobra no es válido.");

        RuleFor(c => c.CodigoActivado)
            .IsInEnum().WithMessage("El código activado no es válido.");

        RuleFor(c => c.Inicio)
            .Must(inicio => inicio != default).WithMessage("La hora de inicio es obligatoria.")
            .Must(inicio => inicio <= DateTimeOffset.UtcNow + ToleranciaReloj)
            .WithMessage("La hora de inicio no puede estar en el futuro.");

        RuleFor(c => c.Fin)
            .Must((c, fin) => fin is null || fin >= c.Inicio)
            .WithMessage("La hora de término no puede ser anterior a la de inicio.")
            .Must(fin => fin is null || fin <= DateTimeOffset.UtcNow + ToleranciaReloj)
            .WithMessage("La hora de término no puede estar en el futuro.");

        RuleFor(c => c.Observaciones)
            .MaximumLength(500)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.Observaciones));
    }
}
