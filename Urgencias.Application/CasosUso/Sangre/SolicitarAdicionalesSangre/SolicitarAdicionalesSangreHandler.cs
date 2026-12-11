using MediatR;
using Urgencias.Application.CasosUso.Sangre.SolicitarSangreEstabilizacion;
using Urgencias.Application.Comun;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Comun;

namespace Urgencias.Application.CasosUso.Sangre.SolicitarAdicionalesSangre;

public sealed class SolicitarAdicionalesSangreHandler
    : IRequestHandler<SolicitarAdicionalesSangreCommand, Resultado<SolicitudSangreResponse>>
{
    private readonly IIngresoUrgenciasRepositorio _ingresoRepositorio;
    private readonly IRegistroClinicoRepositorio _registroClinicoRepositorio;
    private readonly IBancoDeSangreCliente _bancoDeSangre;

    public SolicitarAdicionalesSangreHandler(
        IIngresoUrgenciasRepositorio ingresoRepositorio,
        IRegistroClinicoRepositorio registroClinicoRepositorio,
        IBancoDeSangreCliente bancoDeSangre)
    {
        _ingresoRepositorio = ingresoRepositorio;
        _registroClinicoRepositorio = registroClinicoRepositorio;
        _bancoDeSangre = bancoDeSangre;
    }

    public async Task<Resultado<SolicitudSangreResponse>> Handle(
        SolicitarAdicionalesSangreCommand request,
        CancellationToken cancellationToken)
    {
        var folio = request.Folio.Trim();
        var folioBanco = request.FolioBancoSangre.Trim();

        var ingreso = await _ingresoRepositorio.ObtenerPorFolioAsync(folio, cancellationToken);

        if (ingreso is null)
        {
            return Resultado<SolicitudSangreResponse>.Fallo(
                "FOLIO_NO_ENCONTRADO",
                $"No se encontró un ingreso con el folio '{folio}'.");
        }

        if (!ingreso.EstaActivo)
        {
            return Resultado<SolicitudSangreResponse>.Fallo(
                "INGRESO_NO_ACTIVO",
                "No es posible pedir sangre adicional para un folio que ya fue egresado.");
        }

        var solicitud = ingreso.SolicitudesSangre.Find(s =>
            string.Equals(s.FolioBancoSangre, folioBanco, StringComparison.OrdinalIgnoreCase));

        if (solicitud is null)
        {
            return Resultado<SolicitudSangreResponse>.Fallo(
                "SOLICITUD_SANGRE_NO_ENCONTRADA",
                $"El folio de Banco '{folioBanco}' no pertenece a este ingreso.");
        }

        if (CodigosBancoSangre.EsEstadoCerrado(solicitud.EstadoBanco))
        {
            return Resultado<SolicitudSangreResponse>.Fallo(
                "SOLICITUD_SANGRE_CERRADA",
                $"La solicitud {folioBanco} está {solicitud.EstadoBanco}: haz una solicitud nueva.");
        }

        var uidAdicional = request.UidAdicional ?? Guid.NewGuid();

        // Reintento de una petición que Banco ya confirmó: no se vuelve a mandar ni a sumar.
        if (solicitud.UidsAdicionales.Contains(uidAdicional))
        {
            return Resultado<SolicitudSangreResponse>.Ok(SolicitudSangreResponse.Desde(folio, solicitud, pendienteEnvio: false, []));
        }

        try
        {
            var acuse = await _bancoDeSangre.SolicitarAdicionalesAsync(
                folioBanco,
                new AdicionalSangre(uidAdicional, request.Cantidad, solicitud.Componente, solicitud.Prioridad),
                cancellationToken);

            await _registroClinicoRepositorio.RegistrarAdicionalSangreAsync(
                ingreso.Id, solicitud.Id, uidAdicional, request.Cantidad, acuse.Estado, cancellationToken);

            solicitud.Solicitadas += request.Cantidad;
            solicitud.UidsAdicionales.Add(uidAdicional);
            solicitud.EstadoBanco = acuse.Estado;

            return Resultado<SolicitudSangreResponse>.Ok(SolicitudSangreResponse.Desde(folio, solicitud, pendienteEnvio: false, []));
        }
        catch (HttpRequestException ex) when (FallosModuloExterno.EsRechazoDeDatos(ex))
        {
            return Resultado<SolicitudSangreResponse>.Fallo(
                "BANCO_RECHAZO_ADICIONALES",
                $"Banco de Sangre rechazó las unidades adicionales: {ex.Message}");
        }
        catch (Exception ex) when (FallosModuloExterno.EsFalloTransitorio(ex, cancellationToken))
        {
            return Resultado<SolicitudSangreResponse>.Fallo(
                "BANCO_NO_DISPONIBLE",
                $"Banco de Sangre no respondió. Reintenta con uidAdicional {uidAdicional} para que no se cuente dos veces.");
        }
    }
}
