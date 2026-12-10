using FluentValidation;
using Urgencias.Application.Comun.Validacion;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Procedimientos.RegistrarProcedimiento;

public sealed class RegistrarProcedimientoValidator : AbstractValidator<RegistrarProcedimientoCommand>
{
    public RegistrarProcedimientoValidator()
    {
        RuleFor(c => c.Folio)
            .NotEmpty().WithMessage("El folio de ingreso es obligatorio.")
            .MaximumLength(50)
            .SinOperadoresNoSql();

        RuleFor(c => c.Tipo)
            .IsInEnum().WithMessage("El tipo de procedimiento no es válido.");

        RuleFor(c => c.Descripcion)
            .NotEmpty().WithMessage("Describe el procedimiento cuando el tipo es \"Otro\".")
            .When(c => c.Tipo == TipoProcedimiento.Otro);

        RuleFor(c => c.Descripcion)
            .MaximumLength(300)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.Descripcion));

        RuleFor(c => c.RegionAnatomica)
            .MaximumLength(100)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.RegionAnatomica));

        RuleFor(c => c.Observaciones)
            .MaximumLength(500)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.Observaciones));
    }
}
