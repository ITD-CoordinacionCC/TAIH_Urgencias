using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Procedimientos.RegistrarConsentimientoInformado;

public sealed class RegistrarConsentimientoInformadoHandler
    : IRequestHandler<RegistrarConsentimientoInformadoCommand, Resultado<RegistrarConsentimientoInformadoResponse>>
{
    // NOM-004 10.1.1.1 a 10.1.1.3: los pone el sistema.
    private const string Institucion = "ISSSTE";
    private const string Establecimiento = "Servicio de Urgencias";
    private const string Titulo = "Carta de consentimiento bajo información";

    private readonly IIngresoUrgenciasRepositorio _ingresoRepositorio;
    private readonly IRegistroClinicoRepositorio _registroClinicoRepositorio;
    private readonly IUsuarioActual _usuarioActual;

    public RegistrarConsentimientoInformadoHandler(
        IIngresoUrgenciasRepositorio ingresoRepositorio,
        IRegistroClinicoRepositorio registroClinicoRepositorio,
        IUsuarioActual usuarioActual)
    {
        _ingresoRepositorio = ingresoRepositorio;
        _registroClinicoRepositorio = registroClinicoRepositorio;
        _usuarioActual = usuarioActual;
    }

    public async Task<Resultado<RegistrarConsentimientoInformadoResponse>> Handle(
        RegistrarConsentimientoInformadoCommand request,
        CancellationToken cancellationToken)
    {
        var folio = request.Folio.Trim();

        // Validación dentro de un comando: se lee del Primario.
        var ingreso = await _ingresoRepositorio.ObtenerPorFolioAsync(folio, cancellationToken);

        if (ingreso is null)
        {
            return Resultado<RegistrarConsentimientoInformadoResponse>.Fallo(
                "FOLIO_NO_ENCONTRADO",
                $"No se encontró un ingreso con el folio '{folio}'.");
        }

        if (!ingreso.EstaActivo)
        {
            return Resultado<RegistrarConsentimientoInformadoResponse>.Fallo(
                "INGRESO_NO_ACTIVO",
                "No es posible registrar el consentimiento en un folio que ya fue egresado.");
        }

        if (ingreso.Estado != EstadoIngresoUrgencias.EnAtencion)
        {
            return Resultado<RegistrarConsentimientoInformadoResponse>.Fallo(
                "VALORACION_NO_INICIADA",
                "Primero se debe iniciar la valoración médica del paciente (CU11).");
        }

        var consentimiento = new ConsentimientoInformado
        {
            Institucion = Institucion,
            Establecimiento = Establecimiento,
            Titulo = Titulo,
            FechaRegistroUtc = DateTimeOffset.UtcNow,
            ClaveProcedimiento = request.ClaveProcedimiento.Trim(),
            ActoAutorizado = request.ActoAutorizado.Trim(),
            RiesgosYBeneficios = request.RiesgosYBeneficios.Trim(),
            AutorizaContingencias = request.AutorizaContingencias,
            Otorgante = request.Otorgante,
            NombreOtorgante = request.NombreOtorgante.Trim(),
            Parentesco = string.IsNullOrWhiteSpace(request.Parentesco) ? null : request.Parentesco.Trim(),
            MotivoNoFirmaPaciente = request.Otorgante == OtorganteConsentimiento.Paciente || string.IsNullOrWhiteSpace(request.MotivoNoFirmaPaciente)
                ? null
                : request.MotivoNoFirmaPaciente.Trim(),
            RegistradoPor = _usuarioActual.UsuarioId,
            NombreMedico = _usuarioActual.Nombre,
            PersonalUuid = _usuarioActual.PersonalUuid,
            Testigo1 = request.Testigo1.Trim(),
            Testigo2 = request.Testigo2.Trim(),
            Aceptado = request.Aceptado,
            FirmadoEnPapel = request.FirmadoEnPapel
        };

        if (!await _registroClinicoRepositorio.AgregarConsentimientoInformadoAsync(ingreso.Id, consentimiento, cancellationToken))
        {
            return Resultado<RegistrarConsentimientoInformadoResponse>.Fallo(
                "INGRESO_NO_ACTIVO",
                "El folio fue egresado mientras se registraba el consentimiento.");
        }

        var aviso = consentimiento.Aceptado
            ? null
            : "No se otorgó el consentimiento: el procedimiento no debe realizarse.";

        return Resultado<RegistrarConsentimientoInformadoResponse>.Ok(new RegistrarConsentimientoInformadoResponse(
            consentimiento.Id,
            ingreso.Folio,
            consentimiento.ClaveProcedimiento,
            consentimiento.Otorgante,
            consentimiento.Aceptado,
            consentimiento.FechaRegistroUtc,
            aviso));
    }
}
