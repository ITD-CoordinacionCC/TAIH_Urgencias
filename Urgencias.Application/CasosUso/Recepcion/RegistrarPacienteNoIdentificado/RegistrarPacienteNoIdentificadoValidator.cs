using FluentValidation;
using Urgencias.Application.Comun.Validacion;

namespace Urgencias.Application.CasosUso.Recepcion.RegistrarPacienteNoIdentificado;

public sealed class RegistrarPacienteNoIdentificadoValidator
    : AbstractValidator<RegistrarPacienteNoIdentificadoCommand>
{
    public RegistrarPacienteNoIdentificadoValidator()
    {
        RuleFor(c => c.MotivoConsulta)
            .NotEmpty().WithMessage("El motivo de consulta es obligatorio.")
            .MaximumLength(500)
            .SinOperadoresNoSql();

        RuleFor(c => c.DescripcionFisica)
            .NotEmpty().WithMessage("La descripción física es obligatoria para identificar al paciente.")
            .MaximumLength(500)
            .SinOperadoresNoSql();

        RuleFor(c => c.FormaLlegada)
            .IsInEnum()
            .WithMessage("La forma de llegada no es válida.");

        RuleFor(c => c.SexoAparente)
            .MaximumLength(30)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.SexoAparente));

        RuleFor(c => c.EdadEstimadaAnios)
            .InclusiveBetween(0, 130)
            .WithMessage("La edad estimada debe estar entre 0 y 130 años.")
            .When(c => c.EdadEstimadaAnios.HasValue);
    }
}
