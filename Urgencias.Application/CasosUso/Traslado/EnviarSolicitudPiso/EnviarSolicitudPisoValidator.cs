using FluentValidation;
using Urgencias.Application.Comun.Validacion;

namespace Urgencias.Application.CasosUso.Traslado.EnviarSolicitudPiso;

public sealed class EnviarSolicitudPisoValidator : AbstractValidator<EnviarSolicitudPisoCommand>
{
    public EnviarSolicitudPisoValidator()
    {
        RuleFor(c => c.Folio)
            .NotEmpty().WithMessage("El folio de ingreso es obligatorio.")
            .MaximumLength(30).WithMessage("El folio no puede exceder 30 caracteres (contrato).")
            .SinOperadoresNoSql();

        RuleFor(c => c.ServicioDestino)
            .IsInEnum().WithMessage("El servicio destino debe ser hospitalización o terapia intensiva.");

        RuleFor(c => c.Motivo)
            .NotEmpty().WithMessage("Indica el motivo del ingreso a piso.")
            .MaximumLength(500)
            .SinOperadoresNoSql();
    }
}
