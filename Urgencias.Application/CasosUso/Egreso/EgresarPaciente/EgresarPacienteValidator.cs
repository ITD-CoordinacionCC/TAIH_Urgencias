using System.Text.RegularExpressions;
using FluentValidation;
using Urgencias.Application.Comun.Validacion;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Egreso.EgresarPaciente;

public sealed class EgresarPacienteValidator : AbstractValidator<EgresarPacienteCommand>
{
    public EgresarPacienteValidator()
    {
        RuleFor(c => c.Folio)
            .NotEmpty().WithMessage("El folio de ingreso es obligatorio.")
            .MaximumLength(50)
            .SinOperadoresNoSql();

        RuleFor(c => c.Tipo)
            .IsInEnum().WithMessage("El tipo de egreso no es válido.");

        RuleFor(c => c.IndicacionesEgreso)
            .NotEmpty().WithMessage("Escribe las indicaciones de egreso para el paciente.")
            .When(c => c.Tipo == TipoEgreso.AltaDomicilio);

        RuleFor(c => c.IndicacionesEgreso)
            .MaximumLength(2000)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.IndicacionesEgreso));

        RuleFor(c => c.UnidadDestino)
            .NotEmpty().WithMessage("Indica la unidad a la que se refiere al paciente.")
            .When(c => c.Tipo == TipoEgreso.ReferenciaOtraUnidad);

        RuleFor(c => c.UnidadDestino)
            .MaximumLength(200)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.UnidadDestino));

        RuleFor(c => c.FolioDestino)
            .NotEmpty().WithMessage("Indica el folio de traslado de Piso Hospitalario (ej. PH-RC-2026-000001).")
            .Matches("^PH-[A-Za-z0-9-]+$", RegexOptions.IgnoreCase)
            .WithMessage("El folio destino de traslado a piso debe corresponder a Piso Hospitalario (prefijo PH-).")
            .When(c => c.Tipo == TipoEgreso.TrasladoPiso);

        RuleFor(c => c.FolioDestino)
            .NotEmpty().WithMessage("Indica el folio de solicitud de Quirófano (ej. QX-SOL-2026-000001).")
            .Matches("^QX-[A-Za-z0-9-]+$", RegexOptions.IgnoreCase)
            .WithMessage("El folio destino de traslado a quirófano debe corresponder a Quirófano (prefijo QX-).")
            .When(c => c.Tipo == TipoEgreso.TrasladoQuirofano);

        RuleFor(c => c.FolioDestino)
            .MaximumLength(30)
            .Matches("^[A-Za-z0-9-]+$").WithMessage("El folio destino solo puede contener letras, números y guiones.")
            .When(c => !string.IsNullOrWhiteSpace(c.FolioDestino));

        RuleFor(c => c.FechaHoraDefuncion)
            .NotNull().WithMessage("Indica la fecha y hora de la defunción.")
            .When(c => c.Tipo == TipoEgreso.Defuncion);

        RuleFor(c => c.FechaHoraDefuncion)
            .Must(f => f!.Value <= DateTimeOffset.UtcNow.AddMinutes(5))
            .WithMessage("La fecha de defunción no puede ser futura.")
            .When(c => c.FechaHoraDefuncion.HasValue);

        RuleFor(c => c.CausaDefuncionCie10)
            .NotEmpty().WithMessage("Indica la causa directa de la defunción con su código CIE-10.")
            .When(c => c.Tipo == TipoEgreso.Defuncion);

        RuleFor(c => c.CausaDefuncionCie10)
            .Matches(@"^[A-Za-z][0-9]{2}(\.[0-9A-Za-z]{1,4})?$").WithMessage("El código CIE-10 no tiene un formato válido (ej. I46.9).")
            .When(c => !string.IsNullOrWhiteSpace(c.CausaDefuncionCie10));

        RuleFor(c => c.Observaciones)
            .MaximumLength(1000)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.Observaciones));
    }
}
