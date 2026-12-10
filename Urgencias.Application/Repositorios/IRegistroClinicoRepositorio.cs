using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.Repositorios;

/// <summary>
/// Escrituras clínicas sobre un ingreso (CU11 a CU21).
/// A diferencia de reemplazar el documento completo, cada método cambia solo su parte
/// en una sola operación atómica de MongoDB. Así, si una enfermera y un médico guardan
/// al mismo tiempo sobre el mismo folio, ninguno borra lo del otro.
/// Todas las operaciones van al nodo Primario.
/// </summary>
public interface IRegistroClinicoRepositorio
{
    /// <summary>
    /// CU11: pasa el ingreso a "En atención" solo si sigue "En espera de atención".
    /// Devuelve false si otro médico la inició primero o si el estado cambió.
    /// </summary>
    Task<bool> IniciarValoracionAsync(
        Guid ingresoId,
        ValoracionMedica valoracion,
        GrupoSanguineo? grupoSanguineo,
        FactorRh? factorRh,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// CU13: agrega un diagnóstico a la lista del ingreso si no está egresado.
    /// Devuelve false si el ingreso ya fue egresado.
    /// </summary>
    Task<bool> AgregarDiagnosticoAsync(
        Guid ingresoId,
        RegistroDiagnostico diagnostico,
        CancellationToken cancellationToken = default);
}