using FluentValidation;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Triage.ConsultarTableroEspera;

public sealed class ConsultarTableroEsperaValidator : AbstractValidator<ConsultarTableroEsperaQuery>
{
    public ConsultarTableroEsperaValidator()
    {
        RuleFor(q => q.Estado)
            .IsInEnum()
            .NotEqual(EstadoIngresoUrgencias.Egresado)
            .WithMessage("El tablero de espera solo admite estados activos (EnEsperaDeTriage, EnEsperaDeAtencion o EnAtencion).")
            .When(q => q.Estado.HasValue);
    }
}
