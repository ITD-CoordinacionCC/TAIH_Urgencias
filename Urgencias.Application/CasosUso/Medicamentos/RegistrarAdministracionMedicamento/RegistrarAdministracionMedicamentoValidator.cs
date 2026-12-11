using FluentValidation;
using Urgencias.Application.Comun.Validacion;

namespace Urgencias.Application.CasosUso.Medicamentos.RegistrarAdministracionMedicamento;

public sealed class RegistrarAdministracionMedicamentoValidator : AbstractValidator<RegistrarAdministracionMedicamentoCommand>
{
    /// <summary>Margen por diferencias de reloj entre equipos.</summary>
    private static readonly TimeSpan ToleranciaReloj = TimeSpan.FromMinutes(5);

    public RegistrarAdministracionMedicamentoValidator()
    {
        RuleFor(c => c.Folio)
            .NotEmpty().WithMessage("El folio de ingreso es obligatorio.")
            .MaximumLength(50)
            .SinOperadoresNoSql();

        RuleFor(c => c.Medicamento)
            .NotEmpty().WithMessage("El nombre del medicamento es obligatorio.")
            .MaximumLength(150)
            .SinOperadoresNoSql();

        // Texto libre mientras no exista el catálogo de Farmacia.
        RuleFor(c => c.ClaveCuadroBasico)
            .MaximumLength(30)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.ClaveCuadroBasico));

        RuleFor(c => c.Dosis)
            .GreaterThan(0).WithMessage("La dosis debe ser mayor a 0.")
            .LessThanOrEqualTo(10000).WithMessage("La dosis no puede ser mayor a 10000.");

        RuleFor(c => c.Unidad)
            .IsInEnum().WithMessage("La unidad no es válida.");

        RuleFor(c => c.Via)
            .IsInEnum().WithMessage("La vía de administración no es válida.");

        RuleFor(c => c.HoraAdministracion)
            .Must(hora => hora != default).WithMessage("La hora de administración es obligatoria.")
            .Must(hora => hora <= DateTimeOffset.UtcNow + ToleranciaReloj)
            .WithMessage("La hora de administración no puede estar en el futuro.");

        RuleFor(c => c.Observaciones)
            .MaximumLength(500)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.Observaciones));
    }
}
