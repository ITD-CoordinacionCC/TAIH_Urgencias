using FluentValidation;
using Urgencias.Application.Comun.Validacion;

namespace Urgencias.Application.CasosUso.Insumos.ActualizarSeguimientoInsumos;

public sealed class ActualizarSeguimientoInsumosValidator : AbstractValidator<ActualizarSeguimientoInsumosCommand>
{
    public ActualizarSeguimientoInsumosValidator()
    {
        RuleFor(c => c.FolioAlmacen)
            .NotEmpty().WithMessage("El folio de Almacén es obligatorio.")
            .MaximumLength(50)
            .SinOperadoresNoSql();
    }
}
