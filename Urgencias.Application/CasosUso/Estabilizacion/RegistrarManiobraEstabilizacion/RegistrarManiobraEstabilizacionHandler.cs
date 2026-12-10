using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Estabilizacion.RegistrarManiobraEstabilizacion;

public sealed class RegistrarManiobraEstabilizacionHandler
    : IRequestHandler<RegistrarManiobraEstabilizacionCommand, Resultado<RegistrarManiobraEstabilizacionResponse>>
{
    /// <summary>Margen por diferencias de reloj entre equipos.</summary>
    private static readonly TimeSpan ToleranciaReloj = TimeSpan.FromMinutes(5);

    private readonly IIngresoUrgenciasRepositorio _ingresoRepositorio;
    private readonly IRegistroClinicoRepositorio _registroClinicoRepositorio;
    private readonly IUsuarioActual _usuarioActual;

    public RegistrarManiobraEstabilizacionHandler(
        IIngresoUrgenciasRepositorio ingresoRepositorio,
        IRegistroClinicoRepositorio registroClinicoRepositorio,
        IUsuarioActual usuarioActual)
    {
        _ingresoRepositorio = ingresoRepositorio;
        _registroClinicoRepositorio = registroClinicoRepositorio;
        _usuarioActual = usuarioActual;
    }

    public async Task<Resultado<RegistrarManiobraEstabilizacionResponse>> Handle(
        RegistrarManiobraEstabilizacionCommand request,
        CancellationToken cancellationToken)
    {
        var folio = request.Folio.Trim();

        // Validación dentro de un comando: se lee del Primario.
        var ingreso = await _ingresoRepositorio.ObtenerPorFolioAsync(folio, cancellationToken);

        if (ingreso is null)
        {
            return Resultado<RegistrarManiobraEstabilizacionResponse>.Fallo(
                "FOLIO_NO_ENCONTRADO",
                $"No se encontró un ingreso con el folio '{folio}'.");
        }

        if (!ingreso.EstaActivo)
        {
            return Resultado<RegistrarManiobraEstabilizacionResponse>.Fallo(
                "INGRESO_NO_ACTIVO",
                "No es posible registrar maniobras en un folio que ya fue egresado.");
        }

        if (request.Inicio < ingreso.HoraLlegadaUtc - ToleranciaReloj)
        {
            return Resultado<RegistrarManiobraEstabilizacionResponse>.Fallo(
                "MANIOBRA_ANTES_DEL_INGRESO",
                "La hora de inicio es anterior a la llegada del paciente a urgencias.");
        }

        // Si se sabe que la paciente NO está embarazada, el Código Mater no aplica.
        if (request.CodigoActivado == CodigoActivado.CodigoMater && ingreso.EstaEmbarazada == false)
        {
            return Resultado<RegistrarManiobraEstabilizacionResponse>.Fallo(
                "CODIGO_MATER_NO_APLICA",
                "El Código Mater solo aplica a pacientes embarazadas o en puerperio.");
        }

        var maniobra = new RegistroManiobraEstabilizacion
        {
            Tipo = request.Tipo,
            CodigoActivado = request.CodigoActivado,
            InicioUtc = request.Inicio.ToUniversalTime(),
            FinUtc = request.Fin?.ToUniversalTime(),
            Resultado = request.Resultado,
            Observaciones = request.Observaciones?.Trim(),
            RegistradoPor = _usuarioActual.UsuarioId,
            RolRegistro = _usuarioActual.Rol ?? string.Empty,
            PersonalUuid = _usuarioActual.PersonalUuid,
            FechaRegistroUtc = DateTimeOffset.UtcNow
        };

        var agregada = await _registroClinicoRepositorio.AgregarManiobraAsync(ingreso.Id, maniobra, cancellationToken);

        if (!agregada)
        {
            return Resultado<RegistrarManiobraEstabilizacionResponse>.Fallo(
                "INGRESO_NO_ACTIVO",
                "El folio fue egresado mientras se registraba la maniobra.");
        }

        var respuesta = new RegistrarManiobraEstabilizacionResponse(
            maniobra.Id,
            ingreso.Folio,
            maniobra.Tipo,
            maniobra.CodigoActivado,
            maniobra.Resultado,
            maniobra.InicioUtc,
            maniobra.FinUtc,
            maniobra.FechaRegistroUtc);

        return Resultado<RegistrarManiobraEstabilizacionResponse>.Ok(respuesta);
    }
}
