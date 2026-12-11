using FluentValidation;
using Urgencias.Application.Comun.Validacion;

namespace Urgencias.Application.CasosUso.Insumos.SolicitarInsumos;

public sealed class SolicitarInsumosValidator : AbstractValidator<SolicitarInsumosCommand>
{
    /// <summary>Límites locales (suposición, Almacén no los ha definido).</summary>
    public const int MaximoPartidas = 20;
    public const int MaximoCantidadPorPartida = 100;

    public SolicitarInsumosValidator()
    {
        RuleFor(c => c.Prioridad)
            .IsInEnum().WithMessage("La prioridad debe ser Normal o Urgente.");

        RuleFor(c => c.Partidas)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Agrega al menos un insumo.")
            .Must(p => p.Count <= MaximoPartidas)
            .WithMessage($"Máximo {MaximoPartidas} insumos por requisición.")
            .Must(p => p.Select(x => x.Clave?.Trim().ToUpperInvariant()).Distinct().Count() == p.Count)
            .WithMessage("No repitas el mismo insumo: suma las cantidades en una sola partida.");

        RuleForEach(c => c.Partidas).ChildRules(partida =>
        {
            partida.RuleFor(p => p.Clave)
                .NotEmpty().WithMessage("La clave del insumo es obligatoria.")
                .MaximumLength(30)
                .SinOperadoresNoSql();

            partida.RuleFor(p => p.Cantidad)
                .InclusiveBetween(1, MaximoCantidadPorPartida)
                .WithMessage($"La cantidad debe estar entre 1 y {MaximoCantidadPorPartida}.");
        });

        RuleFor(c => c.FolioIngreso)
            .MaximumLength(50)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.FolioIngreso));

        RuleFor(c => c.BorradorId)
            .Must(id => id is null || id != Guid.Empty)
            .WithMessage("El borradorId no es válido.");
    }
}
