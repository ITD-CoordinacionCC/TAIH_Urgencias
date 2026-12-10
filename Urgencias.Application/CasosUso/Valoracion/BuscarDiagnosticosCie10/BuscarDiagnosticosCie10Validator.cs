using FluentValidation;
using Urgencias.Application.Comun.Validacion;

namespace Urgencias.Application.CasosUso.Valoracion.BuscarDiagnosticosCie10;

public sealed class BuscarDiagnosticosCie10Validator : AbstractValidator<BuscarDiagnosticosCie10Query>
{
    public BuscarDiagnosticosCie10Validator()
    {
        // Solo letras (con acentos), números, espacios, punto, coma y guion: nada que MongoDB pueda interpretar.
        RuleFor(q => q.Texto)
            .NotEmpty().WithMessage("Escribe al menos 2 caracteres para buscar.")
            .Length(2, 60).WithMessage("La búsqueda debe tener entre 2 y 60 caracteres.")
            .Matches(@"^[\p{L}\p{N} .,\-]+$").WithMessage("La búsqueda solo admite letras, números, espacios, punto, coma y guion.")
            .SinOperadoresNoSql();
    }
}