using FluentValidation;
using Urgencias.Application.Comun.Validacion;
using Urgencias.Domain.Entidades;

namespace Urgencias.Application.CasosUso.Valoracion.RegistrarDiagnostico;

public sealed class RegistrarDiagnosticoValidator : AbstractValidator<RegistrarDiagnosticoCommand>
{
    public RegistrarDiagnosticoValidator()
    {
        RuleFor(c => c.Folio)
            .NotEmpty().WithMessage("El folio de ingreso es obligatorio.")
            .MaximumLength(50)
            .SinOperadoresNoSql();

        RuleFor(c => c.CodigoCie10)
            .NotEmpty().WithMessage("El código CIE-10 es obligatorio.")
            .MaximumLength(10)
            .Must(DiagnosticoCie10.TieneFormatoCodigo)
            .WithMessage("El código CIE-10 no tiene un formato válido (ejemplo: I21.9).");

        RuleFor(c => c.Tipo)
            .IsInEnum()
            .WithMessage("El tipo de diagnóstico debe ser Principal o Secundario.");

        RuleFor(c => c.Certeza)
            .IsInEnum()
            .WithMessage("La certeza del diagnóstico debe ser Presuntivo o Definitivo.");

        RuleFor(c => c.Observaciones)
            .MaximumLength(500)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.Observaciones));
    }
}