using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;

namespace Urgencias.Application.CasosUso.Medicamentos;

/// <summary>
/// CU18: consulta las alergias del paciente en Expediente Clínico y las compara con los medicamentos.
/// La usan CU18 (consulta) y CU19 (antes de prescribir). Si Expediente no responde, NO lanza error:
/// regresa Verificado = false para que la atención siga (mismo criterio que la valoración, CU11).
/// </summary>
public static class VerificacionAlergias
{
    public static async Task<ResultadoVerificacionAlergias> VerificarAsync(
        IExpedienteClinicoCliente expediente,
        Guid pacienteUuid,
        IReadOnlyCollection<string> medicamentos,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(expediente);
        ArgumentNullException.ThrowIfNull(medicamentos);

        if (pacienteUuid == Guid.Empty)
        {
            return NoVerificado("El ingreso no tiene UUID de paciente: no se pudieron consultar sus alergias.");
        }

        ExpedientePacienteDto? paciente;
        try
        {
            paciente = await expediente.BuscarPacientePorUuidAsync(pacienteUuid, cancellationToken);
        }
        catch (Exception ex) when ((ex is HttpRequestException or TimeoutException or TaskCanceledException)
                                   && !cancellationToken.IsCancellationRequested)
        {
            return NoVerificado("Expediente Clínico no respondió: las alergias no se verificaron.");
        }

        if (paciente is null)
        {
            return NoVerificado("El paciente no está en Expediente Clínico: las alergias no se verificaron.");
        }

        if (paciente.EsProvisional)
        {
            return NoVerificado("Paciente no identificado: no hay antecedentes de alergias que revisar.");
        }

        var alergias = paciente.Alergias
            .Where(a => !string.IsNullOrWhiteSpace(a))
            .Select(a => a.Trim())
            .ToList();

        var coincidencias = alergias
            .Where(alergia => medicamentos.Any(medicamento => ComparadorAlergias.Coincide(alergia, medicamento)))
            .ToList();

        return new ResultadoVerificacionAlergias(true, alergias, coincidencias, null);
    }

    private static ResultadoVerificacionAlergias NoVerificado(string aviso) =>
        new(false, [], [], aviso);
}
