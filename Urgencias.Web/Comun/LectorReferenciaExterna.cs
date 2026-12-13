using System.Text.Json;
using Urgencias.Application.CasosUso.Referencias.RecibirReferenciaExterna;

namespace Urgencias.Web.Comun;

/// <summary>
/// Lee el cuerpo que manda Consulta Externa a POST /api/externa/v1/referencias (CU30), acordado el 10 dic:
/// - Con el sobre del contrato { data: { type, attributes: {...} } } o plano (compatibilidad).
/// - diagnostico como objeto { codigoCie10, descripcion } (igual que Expediente) o como texto.
/// Un campo con tipo equivocado se deja vacío y el validador de MediatR responde qué falta.
/// </summary>
public static class LectorReferenciaExterna
{
    public static RecibirReferenciaExternaCommand Leer(JsonElement cuerpo)
    {
        var a = cuerpo;
        if (cuerpo.ValueKind == JsonValueKind.Object &&
            Propiedad(cuerpo, "data") is { ValueKind: JsonValueKind.Object } data &&
            Propiedad(data, "attributes") is { ValueKind: JsonValueKind.Object } atributos)
        {
            a = atributos;
        }

        string? codigoCie10 = null;
        string? diagnostico = null;
        if (Propiedad(a, "diagnostico") is { } d)
        {
            if (d.ValueKind == JsonValueKind.Object)
            {
                codigoCie10 = Texto(d, "codigoCie10");
                var descripcion = Texto(d, "descripcion");
                diagnostico = string.Join(" ", new[] { codigoCie10, descripcion }.Where(t => !string.IsNullOrWhiteSpace(t)));
            }
            else if (d.ValueKind == JsonValueKind.String)
            {
                diagnostico = d.GetString();
            }
        }

        return new RecibirReferenciaExternaCommand(
            Texto(a, "moduloOrigen") ?? string.Empty,
            Texto(a, "folioReferencia") ?? string.Empty,
            Guid.TryParse(Texto(a, "pacienteUuid"), out var paciente) ? paciente : Guid.Empty,
            Texto(a, "motivo") ?? string.Empty,
            string.IsNullOrWhiteSpace(diagnostico) ? null : diagnostico,
            Texto(a, "prioridad"),
            Guid.TryParse(Texto(a, "personalUuid") ?? Texto(a, "medicoSolicitanteUuid"), out var personal) ? personal : null,
            codigoCie10);
    }

    private static JsonElement? Propiedad(JsonElement objeto, string nombre)
    {
        if (objeto.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return objeto.EnumerateObject()
            .Where(propiedad => string.Equals(propiedad.Name, nombre, StringComparison.OrdinalIgnoreCase))
            .Select(propiedad => (JsonElement?)propiedad.Value)
            .FirstOrDefault();
    }

    private static string? Texto(JsonElement objeto, string nombre) =>
        Propiedad(objeto, nombre) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;
}
