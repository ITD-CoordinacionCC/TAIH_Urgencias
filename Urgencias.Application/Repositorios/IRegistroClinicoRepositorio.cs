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

    /// <summary>
    /// CU12: guarda la nota inicial solo si el ingreso está "En atención" y aún no tiene una.
    /// Devuelve false si otro médico la registró primero o si el estado cambió.
    /// </summary>
    Task<bool> RegistrarNotaInicialAsync(
        Guid ingresoId,
        NotaInicialUrgencias nota,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// CU27: agrega una nota de evolución si el ingreso sigue "En atención".
    /// Devuelve false si el ingreso cambió de estado (por ejemplo, ya fue egresado).
    /// </summary>
    Task<bool> AgregarNotaEvolucionAsync(
        Guid ingresoId,
        NotaEvolucion nota,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// CU26: egresa al paciente (estado Egresado + datos del egreso) en una sola operación,
    /// solo si aún no estaba egresado. Devuelve false si otro usuario lo egresó primero.
    /// </summary>
    Task<bool> RegistrarEgresoAsync(
        Guid ingresoId,
        EgresoUrgencias egreso,
        CancellationToken cancellationToken = default);

    /// <summary>CU29: guarda el resultado del envío del reporte de atención a Expediente.</summary>
    Task<bool> ActualizarEnvioReporteAsync(
        Guid ingresoId,
        string estadoEnvio,
        string? folioDocumento,
        string? motivoRechazo,
        DateTimeOffset fechaIntentoUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// CU14: agrega una maniobra de estabilización si el ingreso no está egresado.
    /// </summary>
    Task<bool> AgregarManiobraAsync(
        Guid ingresoId,
        RegistroManiobraEstabilizacion maniobra,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// CU17: agrega un procedimiento si el ingreso sigue "En atención".
    /// </summary>
    Task<bool> AgregarProcedimientoAsync(
        Guid ingresoId,
        RegistroProcedimiento procedimiento,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// CU15: guarda la solicitud de sangre ANTES de mandarla a Banco (estado PENDIENTE_ENVIO),
    /// para reintentar con el mismo UID si Banco no responde. False si el ingreso ya fue egresado.
    /// </summary>
    Task<bool> AgregarSolicitudSangreAsync(
        Guid ingresoId,
        SolicitudSangreEstabilizacion solicitud,
        CancellationToken cancellationToken = default);

    /// <summary>CU15: Banco aceptó la solicitud; se guarda su folio y su estado.</summary>
    Task<bool> ConfirmarEnvioSolicitudSangreAsync(
        Guid ingresoId,
        Guid solicitudId,
        string folioBancoSangre,
        string estadoBanco,
        CancellationToken cancellationToken = default);

    /// <summary>CU15: Banco aceptó unidades adicionales; se suman a las solicitadas.</summary>
    Task<bool> RegistrarAdicionalSangreAsync(
        Guid ingresoId,
        Guid solicitudId,
        Guid uidAdicional,
        int cantidad,
        string estadoBanco,
        CancellationToken cancellationToken = default);

    /// <summary>CU15/CU23: guarda el estado y las unidades entregadas que reporta Banco.</summary>
    Task<bool> ActualizarEstadoSolicitudSangreAsync(
        Guid ingresoId,
        Guid solicitudId,
        string estadoBanco,
        int entregadas,
        DateTimeOffset fechaConsultaUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// CU20: agrega un medicamento administrado si el ingreso no está egresado.
    /// </summary>
    Task<bool> AgregarAdministracionMedicamentoAsync(
        Guid ingresoId,
        RegistroAdministracionMedicamento administracion,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// CU19: agrega una receta si el ingreso no está egresado.
    /// </summary>
    Task<bool> AgregarRecetaAsync(
        Guid ingresoId,
        RecetaUrgencias receta,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// CU19/CU23: guarda lo que respondió Farmacia sobre la receta.
    /// </summary>
    Task<bool> ActualizarEstadoRecetaAsync(
        Guid ingresoId,
        Guid recetaId,
        string? folioFarmacia,
        string estado,
        string? mensaje,
        IReadOnlyList<PartidaSurtida> surtido,
        DateTimeOffset fechaUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// CU22: agrega el estudio pedido a Imagenología si el ingreso no está egresado.
    /// </summary>
    Task<bool> AgregarSolicitudImagenAsync(
        Guid ingresoId,
        SolicitudEstudioImagenRegistro solicitud,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// CU22/CU23: guarda lo que respondió Imagenología. El folio solo se escribe si viene.
    /// </summary>
    Task<bool> ActualizarEstadoSolicitudImagenAsync(
        Guid ingresoId,
        Guid solicitudId,
        string? folioImagenologia,
        string estado,
        string? resultado,
        DateTimeOffset fechaUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// CU16: agrega un consentimiento informado si el ingreso no está egresado.
    /// </summary>
    Task<bool> AgregarConsentimientoInformadoAsync(
        Guid ingresoId,
        ConsentimientoInformado consentimiento,
        CancellationToken cancellationToken = default);
}
