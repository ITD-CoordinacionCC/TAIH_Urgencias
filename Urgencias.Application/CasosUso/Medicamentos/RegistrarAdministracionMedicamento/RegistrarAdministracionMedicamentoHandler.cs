using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;

namespace Urgencias.Application.CasosUso.Medicamentos.RegistrarAdministracionMedicamento;

public sealed class RegistrarAdministracionMedicamentoHandler
    : IRequestHandler<RegistrarAdministracionMedicamentoCommand, Resultado<RegistrarAdministracionMedicamentoResponse>>
{
    /// <summary>Margen por diferencias de reloj entre equipos.</summary>
    private static readonly TimeSpan ToleranciaReloj = TimeSpan.FromMinutes(5);

    private readonly IIngresoUrgenciasRepositorio _ingresoRepositorio;
    private readonly IRegistroClinicoRepositorio _registroClinicoRepositorio;
    private readonly IUsuarioActual _usuarioActual;

    public RegistrarAdministracionMedicamentoHandler(
        IIngresoUrgenciasRepositorio ingresoRepositorio,
        IRegistroClinicoRepositorio registroClinicoRepositorio,
        IUsuarioActual usuarioActual)
    {
        _ingresoRepositorio = ingresoRepositorio;
        _registroClinicoRepositorio = registroClinicoRepositorio;
        _usuarioActual = usuarioActual;
    }

    public async Task<Resultado<RegistrarAdministracionMedicamentoResponse>> Handle(
        RegistrarAdministracionMedicamentoCommand request,
        CancellationToken cancellationToken)
    {
        var folio = request.Folio.Trim();

        // Validación dentro de un comando: se lee del Primario.
        var ingreso = await _ingresoRepositorio.ObtenerPorFolioAsync(folio, cancellationToken);

        if (ingreso is null)
        {
            return Resultado<RegistrarAdministracionMedicamentoResponse>.Fallo(
                "FOLIO_NO_ENCONTRADO",
                $"No se encontró un ingreso con el folio '{folio}'.");
        }

        if (!ingreso.EstaActivo)
        {
            return Resultado<RegistrarAdministracionMedicamentoResponse>.Fallo(
                "INGRESO_NO_ACTIVO",
                "No es posible registrar medicamentos en un folio que ya fue egresado.");
        }

        if (request.HoraAdministracion < ingreso.HoraLlegadaUtc - ToleranciaReloj)
        {
            return Resultado<RegistrarAdministracionMedicamentoResponse>.Fallo(
                "HORA_ANTES_DEL_INGRESO",
                "La hora de administración es anterior a la llegada del paciente a urgencias.");
        }

        var administracion = new RegistroAdministracionMedicamento
        {
            Medicamento = request.Medicamento.Trim(),
            ClaveCuadroBasico = string.IsNullOrWhiteSpace(request.ClaveCuadroBasico) ? null : request.ClaveCuadroBasico.Trim(),
            Dosis = request.Dosis,
            Unidad = request.Unidad,
            Via = request.Via,
            HoraAdministracionUtc = request.HoraAdministracion.ToUniversalTime(),
            Observaciones = string.IsNullOrWhiteSpace(request.Observaciones) ? null : request.Observaciones.Trim(),
            RegistradoPor = _usuarioActual.UsuarioId,
            RolRegistro = _usuarioActual.Rol ?? string.Empty,
            PersonalUuid = _usuarioActual.PersonalUuid,
            FechaRegistroUtc = DateTimeOffset.UtcNow
        };

        var agregada = await _registroClinicoRepositorio.AgregarAdministracionMedicamentoAsync(
            ingreso.Id, administracion, cancellationToken);

        if (!agregada)
        {
            return Resultado<RegistrarAdministracionMedicamentoResponse>.Fallo(
                "INGRESO_NO_ACTIVO",
                "El folio fue egresado mientras se registraba el medicamento.");
        }

        return Resultado<RegistrarAdministracionMedicamentoResponse>.Ok(new RegistrarAdministracionMedicamentoResponse(
            administracion.Id,
            ingreso.Folio,
            administracion.Medicamento,
            administracion.Dosis,
            administracion.Unidad,
            administracion.Via,
            administracion.HoraAdministracionUtc,
            administracion.FechaRegistroUtc));
    }
}
