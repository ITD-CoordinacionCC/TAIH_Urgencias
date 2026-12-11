using FluentValidation;
using Urgencias.Application.Comun.Validacion;

namespace Urgencias.Application.CasosUso.Insumos.ConfirmarAlertaInsumo;

public sealed class ConfirmarAlertaInsumoValidator : AbstractValidator<ConfirmarAlertaInsumoCommand>
{
    public ConfirmarAlertaInsumoValidator()
    {
        RuleFor(c => c.AlertaId)
            .NotEmpty().WithMessage("Falta el identificador de la alerta.")
            .MaximumLength(64)
            .Matches("^[A-Za-z0-9-]+$").WithMessage("El identificador de la alerta no es válido.")
            .SinOperadoresNoSql();
    }
}
