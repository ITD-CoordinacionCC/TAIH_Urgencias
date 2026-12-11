using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Entidades;

namespace Urgencias.Application.CasosUso.Insumos.SolicitarInsumos;

public sealed class SolicitarInsumosHandler
    : IRequestHandler<SolicitarInsumosCommand, Resultado<RequisicionInsumosResponse>>
{
    private readonly IRequisicionInsumosRepositorio _requisiciones;
    private readonly IIngresoUrgenciasRepositorio _ingresos;
    private readonly IAlmacenCliente _almacen;
    private readonly IUsuarioActual _usuarioActual;

    public SolicitarInsumosHandler(
        IRequisicionInsumosRepositorio requisiciones,
        IIngresoUrgenciasRepositorio ingresos,
        IAlmacenCliente almacen,
        IUsuarioActual usuarioActual)
    {
        _requisiciones = requisiciones;
        _ingresos = ingresos;
        _almacen = almacen;
        _usuarioActual = usuarioActual;
    }

    public async Task<Resultado<RequisicionInsumosResponse>> Handle(
        SolicitarInsumosCommand request,
        CancellationToken cancellationToken)
    {
        // Reintento con el mismo borradorId: no se crea otra requisición.
        if (request.BorradorId is { } borradorId &&
            await _requisiciones.ObtenerPorIdAsync(borradorId, cancellationToken) is { } existente)
        {
            if (existente.EstadoAlmacen != CodigosAlmacen.EstadoPendienteEnvio)
            {
                return Resultado<RequisicionInsumosResponse>.Ok(RequisicionInsumosResponse.Desde(
                    existente, pendienteEnvio: false, ["Esta requisición ya estaba registrada en Almacén."]));
            }

            return await EnviarAAlmacenAsync(existente, cancellationToken);
        }

        var folioIngreso = string.IsNullOrWhiteSpace(request.FolioIngreso) ? null : request.FolioIngreso.Trim();

        if (folioIngreso is not null)
        {
            // Validación dentro de un comando: se lee del Primario.
            var ingreso = await _ingresos.ObtenerPorFolioAsync(folioIngreso, cancellationToken);

            if (ingreso is null)
            {
                return Resultado<RequisicionInsumosResponse>.Fallo(
                    "FOLIO_NO_ENCONTRADO",
                    $"No se encontró un ingreso con el folio '{folioIngreso}'.");
            }

            if (!ingreso.EstaActivo)
            {
                return Resultado<RequisicionInsumosResponse>.Fallo(
                    "INGRESO_NO_ACTIVO",
                    "No es posible pedir insumos para un folio que ya fue egresado.");
            }
        }

        IReadOnlyList<InsumoCatalogoDto> catalogo;
        try
        {
            catalogo = await _almacen.ObtenerCatalogoAsync(cancellationToken);
        }
        catch (Exception ex) when (FallosModuloExterno.EsFalloTransitorio(ex, cancellationToken))
        {
            return Resultado<RequisicionInsumosResponse>.Fallo(
                "ALMACEN_NO_DISPONIBLE",
                "No se pudo leer el catálogo de Almacén. Intenta más tarde.");
        }

        var partidas = new List<PartidaRequisicion>();
        foreach (var partida in request.Partidas)
        {
            var clave = partida.Clave.Trim();
            var insumo = catalogo.FirstOrDefault(i => string.Equals(i.Clave, clave, StringComparison.OrdinalIgnoreCase));

            if (insumo is null)
            {
                return Resultado<RequisicionInsumosResponse>.Fallo(
                    "INSUMO_NO_ENCONTRADO",
                    $"La clave '{clave}' no está en el catálogo de Almacén.");
            }

            partidas.Add(new PartidaRequisicion
            {
                Clave = insumo.Clave,
                Nombre = insumo.Nombre,
                Unidad = insumo.Unidad,
                Solicitada = partida.Cantidad,
                Pendiente = partida.Cantidad
            });
        }

        var requisicion = new RequisicionInsumos
        {
            Id = request.BorradorId ?? Guid.NewGuid(),
            FolioIngreso = folioIngreso,
            Prioridad = request.Prioridad,
            Partidas = partidas,
            EstadoAlmacen = CodigosAlmacen.EstadoPendienteEnvio,
            SolicitadoPor = _usuarioActual.UsuarioId,
            RolSolicitante = _usuarioActual.Rol ?? string.Empty,
            PersonalUuid = _usuarioActual.PersonalUuid,
            FechaSolicitudUtc = DateTimeOffset.UtcNow
        };

        // Se guarda ANTES de enviar: si Almacén no responde, el borradorId queda para reintentar sin duplicar.
        await _requisiciones.AgregarAsync(requisicion, cancellationToken);

        return await EnviarAAlmacenAsync(requisicion, cancellationToken);
    }

    private async Task<Resultado<RequisicionInsumosResponse>> EnviarAAlmacenAsync(
        RequisicionInsumos requisicion,
        CancellationToken cancellationToken)
    {
        var solicitud = new SolicitudInsumosAlmacen(
            requisicion.Id,
            requisicion.Prioridad,
            requisicion.Partidas.Select(p => new PartidaSolicitudInsumo(p.Clave, p.Solicitada)).ToList());

        try
        {
            var acuse = await _almacen.CrearSolicitudAsync(solicitud, cancellationToken);

            await _requisiciones.RegistrarResultadoEnvioAsync(requisicion.Id, acuse.Folio, acuse.Estado, cancellationToken);

            requisicion.FolioAlmacen = acuse.Folio;
            requisicion.EstadoAlmacen = acuse.Estado;

            return Resultado<RequisicionInsumosResponse>.Ok(
                RequisicionInsumosResponse.Desde(requisicion, pendienteEnvio: false, []));
        }
        catch (HttpRequestException ex) when (FallosModuloExterno.EsRechazoDeDatos(ex))
        {
            await _requisiciones.RegistrarResultadoEnvioAsync(
                requisicion.Id, null, CodigosAlmacen.EstadoRechazada, cancellationToken);

            return Resultado<RequisicionInsumosResponse>.Fallo(
                "ALMACEN_RECHAZO_SOLICITUD",
                $"Almacén rechazó la requisición: {ex.Message}");
        }
        catch (Exception ex) when (FallosModuloExterno.EsFalloTransitorio(ex, cancellationToken))
        {
            // CONTRATO-HOSPITAL: si no responde en 5 s, el pedido queda PENDIENTE y el caso de uso sigue.
            return Resultado<RequisicionInsumosResponse>.Ok(RequisicionInsumosResponse.Desde(
                requisicion,
                pendienteEnvio: true,
                ["Almacén no respondió. La requisición quedó guardada; reintenta con el mismo borradorId y no se duplicará."]));
        }
    }
}
