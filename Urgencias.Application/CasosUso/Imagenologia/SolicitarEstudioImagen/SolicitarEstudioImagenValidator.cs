using FluentValidation;
using Urgencias.Application.Comun.Validacion;

namespace Urgencias.Application.CasosUso.Imagenologia.SolicitarEstudioImagen;

public sealed class SolicitarEstudioImagenValidator : AbstractValidator<SolicitarEstudioImagenCommand>
{
    public SolicitarEstudioImagenValidator()
    {
        RuleFor(c => c.Folio)
            .NotEmpty().WithMessage("El folio de ingreso es obligatorio.")
            .MaximumLength(50)
            .SinOperadoresNoSql();

        RuleFor(c => c.Estudio)
            .IsInEnum()
            .WithMessage("El estudio debe ser Radiografia, RadiografiaPortatil, Fluoroscopia, Ultrasonido, Tomografia o Resonancia.");

        RuleFor(c => c.Prioridad)
            .IsInEnum()
            .When(c => c.Prioridad is not null)
            .WithMessage("La prioridad debe ser Normal o Urgente.");

        RuleFor(c => c.Indicaciones)
            .MaximumLength(500)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.Indicaciones));

        RuleFor(c => c.ClaveOrigen)
            .Must(clave => clave is null || clave != Guid.Empty)
            .WithMessage("La claveOrigen no es válida.");
    }
}
