using MediatR;
using Urgencias.Application.CasosUso.Insumos.SolicitarInsumos;
using Urgencias.Application.Comun;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Entidades;

namespace Urgencias.Application.CasosUso.Insumos.ActualizarSeguimientoInsumos;

public sealed class ActualizarSeguimientoInsumosHandler
    : IRequestHandler<ActualizarSeguimientoInsumosCommand, Resultado<RequisicionInsumosResponse>>
{
    private readonly IRequisicionInsumosRepositorio _requisiciones;
    private readonly IAlmacenCliente _almacen;

    public ActualizarSeguimientoInsumosHandler(
        IRequisicionInsumosRepositorio requisiciones,
        IAlmacenCliente almacen)
    {
        _requisiciones = requisiciones;
        _almacen = almacen;
    }

    public async Task<Resultado<RequisicionInsumosResponse>> Handle(
        ActualizarSeguimientoInsumosCommand request,
        CancellationToken cancellationToken)
    {
        var folio = request.FolioAlmacen.Trim();

        var requisicion = await _requisiciones.ObtenerPorFolioAlmacenAsync(folio, cancellationToken);

        if (requisicion is null)
        {
            return Resultado<RequisicionInsumosResponse>.Fallo(
                "REQUISICION_NO_ENCONTRADA",
                $"No hay una requisición de Urgencias con el folio de Almacén '{folio}'.");
        }

        try
        {
            var seguimiento = await _almacen.ConsultarSeguimientoAsync(folio, cancellationToken);

            if (seguimiento is null)
            {
                return Resultado<RequisicionInsumosResponse>.Fallo(
                    "REQUISICION_NO_ENCONTRADA",
                    $"Almacén no reconoce el folio '{folio}'.");
            }

            var partidas = Mezclar(requisicion.Partidas, seguimiento);
            var comprobantes = seguimiento.Comprobantes.Where(c => !string.IsNullOrWhiteSpace(c)).Distinct().ToList();

            await _requisiciones.ActualizarSeguimientoAsync(
                requisicion.Id, seguimiento.Estado, partidas, comprobantes, DateTimeOffset.UtcNow, cancellationToken);

            requisicion.EstadoAlmacen = seguimiento.Estado;
            requisicion.Partidas.Clear();
            requisicion.Partidas.AddRange(partidas);
            requisicion.Comprobantes.Clear();
            requisicion.Comprobantes.AddRange(comprobantes);

            return Resultado<RequisicionInsumosResponse>.Ok(
                RequisicionInsumosResponse.Desde(requisicion, pendienteEnvio: false, []));
        }
        catch (Exception ex) when (FallosModuloExterno.EsFalloTransitorio(ex, cancellationToken))
        {
            return Resultado<RequisicionInsumosResponse>.Fallo(
                "ALMACEN_NO_DISPONIBLE",
                "Almacén no respondió. Se conserva el último estado conocido; intenta más tarde.");
        }
    }

    /// <summary>
    /// Junta lo que pedimos con lo que informa Almacén, partida por partida (por clave).
    /// Suposición: si Almacén no informa cantidades y la requisición está SURTIDA o RECIBIDA,
    /// se entregó completo lo solicitado.
    /// </summary>
    public static List<PartidaRequisicion> Mezclar(
        IEnumerable<PartidaRequisicion> locales,
        SeguimientoInsumosDto seguimiento)
    {
        var resultado = new List<PartidaRequisicion>();

        foreach (var local in locales)
        {
            var remota = seguimiento.Partidas?.FirstOrDefault(p =>
                string.Equals(p.Clave, local.Clave, StringComparison.OrdinalIgnoreCase));

            if (remota is not null)
            {
                resultado.Add(new PartidaRequisicion
                {
                    Clave = local.Clave,
                    Nombre = local.Nombre,
                    Unidad = local.Unidad,
                    Solicitada = local.Solicitada,
                    Aprobada = remota.Aprobada,
                    Despachada = remota.Despachada,
                    Entregada = remota.Entregada,
                    Cancelada = remota.Cancelada,
                    Pendiente = remota.Pendiente
                });
            }
            else if (seguimiento.Partidas is null && CodigosAlmacen.EsSurtidaCompleta(seguimiento.Estado))
            {
                resultado.Add(new PartidaRequisicion
                {
                    Clave = local.Clave,
                    Nombre = local.Nombre,
                    Unidad = local.Unidad,
                    Solicitada = local.Solicitada,
                    Aprobada = local.Solicitada,
                    Despachada = local.Solicitada,
                    Entregada = local.Solicitada,
                    Cancelada = 0,
                    Pendiente = 0
                });
            }
            else
            {
                resultado.Add(local);
            }
        }

        return resultado;
    }
}
