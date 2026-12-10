using FluentValidation;
using Urgencias.Application.Comun.Validacion;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Recepcion.NotificarTrabajoSocial;

public sealed class NotificarTrabajoSocialValidator : AbstractValidator<NotificarTrabajoSocialCommand>
{
    public NotificarTrabajoSocialValidator()
    {
        RuleFor(c => c.Tipo)
            .IsInEnum()
            .WithMessage("El tipo de notificación a Trabajo Social no es válido.");

        RuleFor(c => c.Motivo)
            .NotEmpty().WithMessage("El motivo de la notificación es obligatorio.")
            .MaximumLength(500)
            .SinOperadoresNoSql();

        RuleFor(c => c.FolioIngreso)
            .MaximumLength(50)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.FolioIngreso));

        // Regla de negocio: un caso médico-legal siempre debe marcar aviso al Ministerio Público.
        RuleFor(c => c.RequiereAvisoMinisterioPublico)
            .Equal(true)
            .When(c => c.Tipo == TipoNotificacionTrabajoSocial.CasoMedicoLegal)
            .WithMessage("Los casos médico-legales requieren aviso al Ministerio Público.");
    }
}
