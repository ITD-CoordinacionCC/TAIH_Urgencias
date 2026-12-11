using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;

namespace Urgencias.Application.CasosUso.Insumos.ConfirmarRecepcionInsumos;

public sealed class ConfirmarRecepcionInsumosHandler
    : IRequestHandler<ConfirmarRecepcionInsumosCommand, Resultado<RecepcionInsumosResponse>>
{
    private readonly IRequisicionInsumosRepositorio _requisiciones;
    private readonly IAlmacenCliente _almacen;
    private readonly IUsuarioActual _usuarioActual;

    public ConfirmarRecepcionInsumosHandler(
        IRequisicionInsumosRepositorio requisiciones,
        IAlmacenCliente almacen,
        IUsuarioActual usuarioActual)
    {
        _requisiciones = requisiciones;
        _almacen = almacen;
        _usuarioActual = usuarioActual;
    }

    public async Task<Resultado<RecepcionInsumosResponse>> Handle(
        ConfirmarRecepcionInsumosCommand request,
        CancellationToken cancellationToken)
    {
        var folio = request.FolioAlmacen.Trim();
        var folioSalida = request.FolioSalida.Trim();

        var requisicion = await _requisiciones.ObtenerPorFolioAlmacenAsync(folio, cancellationToken);

        if (requisicion is null)
        {
            return Resultado<RecepcionInsumosResponse>.Fallo(
                "REQUISICION_NO_ENCONTRADA",
                $"No hay una requisición de Urgencias con el folio de Almacén '{folio}'.");
        }

        if (!requisicion.Comprobantes.Exists(c => string.Equals(c, folioSalida, StringComparison.OrdinalIgnoreCase)))
        {
            return Resultado<RecepcionInsumosResponse>.Fallo(
                "COMPROBANTE_NO_ENCONTRADO",
                $"El folio de salida '{folioSalida}' no aparece en el seguimiento. Actualiza el seguimiento o revisa el folio.");
        }

        var existente = requisicion.Recepciones.Find(r =>
            string.Equals(r.FolioSalida, folioSalida, StringComparison.OrdinalIgnoreCase));

        if (existente is { AcuseEnviado: true })
        {
            return Resultado<RecepcionInsumosResponse>.Fallo(
                "RECEPCION_YA_REGISTRADA",
                $"La salida '{folioSalida}' ya se había recibido.");
        }

        foreach (var partida in request.Partidas)
        {
            var pedida = requisicion.Partidas.Find(p =>
                string.Equals(p.Clave, partida.Clave.Trim(), StringComparison.OrdinalIgnoreCase));

            if (pedida is null)
            {
                return Resultado<RecepcionInsumosResponse>.Fallo(
                    "INSUMO_NO_ENCONTRADO",
                    $"La clave '{partida.Clave}' no está en esta requisición.");
            }

            if (partida.CantidadAceptada > pedida.Solicitada)
            {
                return Resultado<RecepcionInsumosResponse>.Fallo(
                    "CANTIDAD_INVALIDA",
                    $"De '{pedida.Clave}' se pidieron {pedida.Solicitada}; no se pueden aceptar {partida.CantidadAceptada}.");
            }
        }

        var recepcion = existente ?? new RecepcionInsumos
        {
            FolioSalida = folioSalida,
            RecibidoPor = _usuarioActual.UsuarioId,
            Rol = _usuarioActual.Rol ?? string.Empty,
            PersonalUuid = _usuarioActual.PersonalUuid,
            Partidas = request.Partidas
                .Select(p => new PartidaRecibida { Clave = p.Clave.Trim().ToUpperInvariant(), CantidadAceptada = p.CantidadAceptada })
                .ToList(),
            Observaciones = string.IsNullOrWhiteSpace(request.Observaciones) ? null : request.Observaciones.Trim(),
            FechaRecepcionUtc = DateTimeOffset.UtcNow,
            AcuseEnviado = false
        };

        // La recepción es un hecho de Urgencias: se guarda primero, aunque Almacén no responda.
        if (existente is null &&
            !await _requisiciones.AgregarRecepcionAsync(requisicion.Id, recepcion, cancellationToken))
        {
            return Resultado<RecepcionInsumosResponse>.Fallo(
                "RECEPCION_YA_REGISTRADA",
                $"Otra persona registró la salida '{folioSalida}' al mismo tiempo.");
        }

        var acuse = new AcuseRecepcionInsumos(
            recepcion.FolioSalida,
            recepcion.RecibidoPor,
            recepcion.Rol,
            recepcion.PersonalUuid,
            recepcion.Partidas.Select(p => new PartidaAceptadaInsumo(p.Clave, p.CantidadAceptada)).ToList(),
            recepcion.Observaciones);

        try
        {
            var estado = await _almacen.ConfirmarRecepcionAsync(folio, acuse, cancellationToken);

            await _requisiciones.MarcarAcuseRecepcionAsync(requisicion.Id, recepcion.FolioSalida, estado, cancellationToken);

            return Resultado<RecepcionInsumosResponse>.Ok(
                new RecepcionInsumosResponse(folio, recepcion.FolioSalida, estado, AcusePendiente: false));
        }
        catch (HttpRequestException ex) when (FallosModuloExterno.EsRechazoDeDatos(ex))
        {
            return Resultado<RecepcionInsumosResponse>.Fallo(
                "ALMACEN_RECHAZO_ACUSE",
                $"La recepción quedó guardada, pero Almacén rechazó el acuse: {ex.Message}");
        }
        catch (Exception ex) when (FallosModuloExterno.EsFalloTransitorio(ex, cancellationToken))
        {
            return Resultado<RecepcionInsumosResponse>.Ok(
                new RecepcionInsumosResponse(folio, recepcion.FolioSalida, requisicion.EstadoAlmacen, AcusePendiente: true));
        }
    }
}
