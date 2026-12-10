using FluentValidation;
using Urgencias.Application.Comun.Validacion;

namespace Urgencias.Application.CasosUso.Triage.RegistrarSignosVitales;

/// <summary>
/// Valida rangos fisiológicamente posibles para evitar captura de valores imposibles en CU07.
/// </summary>
public sealed class RegistrarSignosVitalesValidator : AbstractValidator<RegistrarSignosVitalesCommand>
{
    public RegistrarSignosVitalesValidator()
    {
        RuleFor(c => c.Folio)
            .NotEmpty().WithMessage("El folio de ingreso es obligatorio.")
            .MaximumLength(50)
            .SinOperadoresNoSql();

        RuleFor(c => c.PresionSistolicaMmHg)
            .InclusiveBetween(30, 300)
            .WithMessage("La presión sistólica debe estar entre 30 y 300 mmHg.");

        RuleFor(c => c.PresionDiastolicaMmHg)
            .InclusiveBetween(20, 200)
            .WithMessage("La presión diastólica debe estar entre 20 y 200 mmHg.")
            .LessThan(c => c.PresionSistolicaMmHg)
            .WithMessage("La presión diastólica debe ser estrictamente menor que la presión sistólica.");

        RuleFor(c => c.FrecuenciaCardiacaLpm)
            .InclusiveBetween(0, 300)
            .WithMessage("La frecuencia cardiaca debe estar entre 0 y 300 lpm.");

        RuleFor(c => c.FrecuenciaRespiratoriaRpm)
            .InclusiveBetween(0, 80)
            .WithMessage("La frecuencia respiratoria debe estar entre 0 y 80 rpm.");

        RuleFor(c => c.TemperaturaCelsius)
            .InclusiveBetween(25.0m, 45.0m)
            .WithMessage("La temperatura debe estar entre 25.0 y 45.0 °C.");

        RuleFor(c => c.SaturacionOxigenoPorcentaje)
            .InclusiveBetween(0, 100)
            .WithMessage("La saturación de oxígeno (SpO2) debe estar entre 0 y 100 %.");

        RuleFor(c => c.GlucosaMgDl)
            .InclusiveBetween(10, 1500)
            .WithMessage("La glucosa capilar debe estar entre 10 y 1500 mg/dL.")
            .When(c => c.GlucosaMgDl.HasValue);

        RuleFor(c => c.EscalaDolorEva)
            .InclusiveBetween(0, 10)
            .WithMessage("La escala de dolor (EVA) debe estar entre 0 y 10.");

        RuleFor(c => c.EscalaGlasgow)
            .InclusiveBetween(3, 15)
            .WithMessage("La escala de Glasgow debe estar entre 3 y 15.");

        RuleFor(c => c.Observaciones)
            .MaximumLength(500)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.Observaciones));
    }
}
