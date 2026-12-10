using FluentValidation;
using Urgencias.Application.Comun.Validacion;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Recepcion.RegistrarIngresoUrgencias;

public sealed class RegistrarIngresoUrgenciasValidator : AbstractValidator<RegistrarIngresoUrgenciasCommand>
{
    public RegistrarIngresoUrgenciasValidator()
    {
        RuleFor(c => c.PacienteUuid)
            .NotEmpty()
            .WithMessage("El UUID del paciente es obligatorio.");

        RuleFor(c => c.MotivoConsulta)
            .NotEmpty().WithMessage("El motivo de consulta es obligatorio.")
            .MaximumLength(500)
            .SinOperadoresNoSql();

        RuleFor(c => c.FormaLlegada)
            .IsInEnum()
            .WithMessage("La forma de llegada no es válida.");

        RuleFor(c => c.TipoDerechohabiente)
            .IsInEnum()
            .NotEqual(TipoDerechohabiente.NoIdentificado)
            .WithMessage("Para pacientes identificados el tipo debe ser Trabajador, Pensionado o Familiar (use CU04 para no identificados).");

        RuleFor(c => c.ResponsableNombre)
            .MaximumLength(150)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.ResponsableNombre));

        RuleFor(c => c.ResponsableTelefono)
            .MaximumLength(30)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.ResponsableTelefono));

        RuleFor(c => c.ResponsableParentesco)
            .MaximumLength(60)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.ResponsableParentesco));
    }
}
