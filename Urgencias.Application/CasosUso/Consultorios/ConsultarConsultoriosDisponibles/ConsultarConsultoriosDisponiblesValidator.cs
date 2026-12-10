using FluentValidation;
using Urgencias.Application.Comun.Validacion;

namespace Urgencias.Application.CasosUso.Consultorios.ConsultarConsultoriosDisponibles;

public sealed class ConsultarConsultoriosDisponiblesValidator
    : AbstractValidator<ConsultarConsultoriosDisponiblesQuery>
{
    public ConsultarConsultoriosDisponiblesValidator()
    {
        RuleFor(q => q.Area)
            .MaximumLength(100)
            .SinOperadoresNoSql()
            .When(q => !string.IsNullOrWhiteSpace(q.Area));
    }
}
