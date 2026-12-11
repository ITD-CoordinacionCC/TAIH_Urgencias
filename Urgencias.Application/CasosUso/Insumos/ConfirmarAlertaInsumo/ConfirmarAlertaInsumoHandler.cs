using System.Net;
using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos;

namespace Urgencias.Application.CasosUso.Insumos.ConfirmarAlertaInsumo;

public sealed class ConfirmarAlertaInsumoHandler
    : IRequestHandler<ConfirmarAlertaInsumoCommand, Resultado<ConfirmarAlertaInsumoResponse>>
{
    private readonly IAlmacenAlertasCliente _almacen;
    private readonly IUsuarioActual _usuarioActual;
    private readonly ITokenUsuarioActual _tokenUsuario;

    public ConfirmarAlertaInsumoHandler(
        IAlmacenAlertasCliente almacen,
        IUsuarioActual usuarioActual,
        ITokenUsuarioActual tokenUsuario)
    {
        _almacen = almacen;
        _usuarioActual = usuarioActual;
        _tokenUsuario = tokenUsuario;
    }

    public async Task<Resultado<ConfirmarAlertaInsumoResponse>> Handle(
        ConfirmarAlertaInsumoCommand request,
        CancellationToken cancellationToken)
    {
        if (_usuarioActual.PersonalUuid is not { } personalUuid || personalUuid == Guid.Empty)
        {
            return Resultado<ConfirmarAlertaInsumoResponse>.Fallo(
                "PERSONAL_SIN_IDENTIFICADOR",
                "Tu sesión no trae personalUuid; Almacén necesita saber quién confirma.");
        }

        var token = await _tokenUsuario.ObtenerAccessTokenAsync();

        try
        {
            await _almacen.AcusarAlertaAsync(request.AlertaId.Trim(), personalUuid, token, cancellationToken);
        }
        catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            return Resultado<ConfirmarAlertaInsumoResponse>.Fallo(
                "ALMACEN_TOKEN_RECHAZADO",
                "Almacén no aceptó tu sesión. Entra con tu cuenta de Seguridad (SSO) para confirmar a tu nombre.");
        }
        catch (HttpRequestException ex) when (ex.StatusCode is >= HttpStatusCode.BadRequest and < HttpStatusCode.InternalServerError
                                              and not HttpStatusCode.RequestTimeout and not HttpStatusCode.TooManyRequests)
        {
            return Resultado<ConfirmarAlertaInsumoResponse>.Fallo(
                "ALMACEN_RECHAZO_ACUSE",
                $"Almacén rechazó el acuse: {ex.Message}");
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested &&
                                   ex is HttpRequestException or TimeoutException or TaskCanceledException)
        {
            return Resultado<ConfirmarAlertaInsumoResponse>.Fallo(
                "ALMACEN_NO_DISPONIBLE",
                "Almacén no respondió. Intenta confirmar de nuevo en unos segundos.");
        }

        return Resultado<ConfirmarAlertaInsumoResponse>.Ok(
            new ConfirmarAlertaInsumoResponse(request.AlertaId.Trim(), personalUuid, DateTimeOffset.UtcNow));
    }
}
