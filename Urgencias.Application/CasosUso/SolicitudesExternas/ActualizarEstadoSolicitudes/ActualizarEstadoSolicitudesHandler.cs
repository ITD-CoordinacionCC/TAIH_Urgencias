using MediatR;
using Urgencias.Application.CasosUso.Insumos.ActualizarSeguimientoInsumos;
using Urgencias.Application.CasosUso.Sangre.ActualizarSolicitudSangre;
using Urgencias.Application.Comun;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.SolicitudesExternas.ActualizarEstadoSolicitudes;

public sealed class ActualizarEstadoSolicitudesHandler
    : IRequestHandler<ActualizarEstadoSolicitudesCommand, Resultado<EstadoSolicitudesResponse>>
{
    private readonly IIngresoUrgenciasRepositorio _ingresos;
    private readonly IRegistroClinicoRepositorio _registroClinico;
    private readonly IRequisicionInsumosRepositorio _requisiciones;
    private readonly IBancoDeSangreCliente _banco;
    private readonly IImagenologiaCliente _imagenologia;
    private readonly IAlmacenCliente _almacen;
    private readonly IFarmaciaCliente _farmacia;

    public ActualizarEstadoSolicitudesHandler(
        IIngresoUrgenciasRepositorio ingresos,
        IRegistroClinicoRepositorio registroClinico,
        IRequisicionInsumosRepositorio requisiciones,
        IBancoDeSangreCliente banco,
        IImagenologiaCliente imagenologia,
        IAlmacenCliente almacen,
        IFarmaciaCliente farmacia)
    {
        _ingresos = ingresos;
        _registroClinico = registroClinico;
        _requisiciones = requisiciones;
        _banco = banco;
        _imagenologia = imagenologia;
        _almacen = almacen;
        _farmacia = farmacia;
    }

    public async Task<Resultado<EstadoSolicitudesResponse>> Handle(
        ActualizarEstadoSolicitudesCommand request,
        CancellationToken cancellationToken)
    {
        var folio = request.Folio.Trim();

        // Comando: se lee del Primario.
        var ingreso = await _ingresos.ObtenerPorFolioAsync(folio, cancellationToken);

        if (ingreso is null)
        {
            return Resultado<EstadoSolicitudesResponse>.Fallo(
                "FOLIO_NO_ENCONTRADO",
                $"No se encontró un ingreso con el folio '{folio}'.");
        }

        var filas = new List<SolicitudExternaEstadoDto>();
        var avisos = new List<string>();

        await ActualizarSangreAsync(ingreso, filas, avisos, cancellationToken);
        await ActualizarEstudiosImagenAsync(ingreso, filas, avisos, cancellationToken);
        await ActualizarInsumosAsync(ingreso.Folio, filas, avisos, cancellationToken);
        await ActualizarRecetasAsync(ingreso, filas, avisos, cancellationToken);
        AgregarTraslado(ingreso, filas);

        var pendientes = filas.Count(f => f.PendienteEnvio);
        if (pendientes > 0)
        {
            avisos.Add($"Hay {pendientes} solicitud(es) pendiente(s) de envío: reintenta desde la pantalla de cada una.");
        }

        return Resultado<EstadoSolicitudesResponse>.Ok(new EstadoSolicitudesResponse(
            ingreso.Folio,
            filas.OrderByDescending(f => f.FechaSolicitudUtc).ToList(),
            avisos));
    }

    private async Task ActualizarSangreAsync(
        IngresoUrgencias ingreso,
        List<SolicitudExternaEstadoDto> filas,
        List<string> avisos,
        CancellationToken cancellationToken)
    {
        var disponible = true;

        foreach (var solicitud in ingreso.SolicitudesSangre)
        {
            var folioBanco = solicitud.FolioBancoSangre;
            string? detalle = null;
            var actualizada = false;

            if (disponible && !string.IsNullOrWhiteSpace(folioBanco))
            {
                try
                {
                    var estado = await _banco.ConsultarSolicitudAsync(folioBanco, cancellationToken);

                    if (estado is null)
                    {
                        avisos.Add($"Banco de Sangre no reconoce el folio {folioBanco}.");
                    }
                    else
                    {
                        var entregadas = ActualizarSolicitudSangreHandler.CalcularEntregadas(solicitud, estado);
                        var ahora = DateTimeOffset.UtcNow;

                        await _registroClinico.ActualizarEstadoSolicitudSangreAsync(
                            ingreso.Id, solicitud.Id, estado.Estado, entregadas, ahora, cancellationToken);

                        solicitud.EstadoBanco = estado.Estado;
                        solicitud.Entregadas = entregadas;
                        solicitud.FechaUltimaConsultaUtc = ahora;
                        detalle = estado.Motivo;
                        actualizada = true;
                    }
                }
                catch (Exception ex) when (FallosModuloExterno.EsFalloTransitorio(ex, cancellationToken))
                {
                    disponible = false;
                    avisos.Add(AvisoNoResponde("Banco de Sangre"));
                }
            }

            filas.Add(new SolicitudExternaEstadoDto(
                DepartamentoExterno.BancoDeSangre,
                $"Sangre: {solicitud.Componente}, {solicitud.Entregadas} de {solicitud.Solicitadas} unidades entregadas",
                folioBanco,
                solicitud.EstadoBanco,
                CodigosBancoSangre.AEstadoGenerico(solicitud.EstadoBanco),
                detalle,
                EsPendienteEnvio(solicitud.EstadoBanco),
                actualizada,
                solicitud.FechaSolicitudUtc,
                solicitud.FechaUltimaConsultaUtc));
        }
    }

    private async Task ActualizarEstudiosImagenAsync(
        IngresoUrgencias ingreso,
        List<SolicitudExternaEstadoDto> filas,
        List<string> avisos,
        CancellationToken cancellationToken)
    {
        var disponible = true;

        foreach (var estudio in ingreso.SolicitudesImagen)
        {
            var folioImagen = estudio.FolioImagenologia;
            var actualizada = false;

            if (disponible && !string.IsNullOrWhiteSpace(folioImagen))
            {
                try
                {
                    var estado = await _imagenologia.ConsultarSolicitudAsync(folioImagen, cancellationToken);

                    if (estado is null)
                    {
                        avisos.Add($"Imagenología no reconoce el folio {folioImagen}.");
                    }
                    else
                    {
                        var resultado = estado.Informe?.Impresion ?? estado.MotivoCancelacion;
                        var ahora = DateTimeOffset.UtcNow;

                        await _registroClinico.ActualizarEstadoSolicitudImagenAsync(
                            ingreso.Id, estudio.Id, folioImagen, estado.Estado, resultado, ahora, cancellationToken);

                        estudio.EstadoImagenologia = estado.Estado;
                        estudio.Resultado = resultado;
                        estudio.FechaUltimaConsultaUtc = ahora;
                        actualizada = true;
                    }
                }
                catch (Exception ex) when (FallosModuloExterno.EsFalloTransitorio(ex, cancellationToken))
                {
                    disponible = false;
                    avisos.Add(AvisoNoResponde("Imagenología"));
                }
            }

            filas.Add(new SolicitudExternaEstadoDto(
                DepartamentoExterno.Imagenologia,
                $"Estudio: {estudio.Estudio} ({estudio.Prioridad})",
                folioImagen,
                estudio.EstadoImagenologia,
                CodigosImagenologia.AEstadoGenerico(estudio.EstadoImagenologia),
                estudio.Resultado,
                EsPendienteEnvio(estudio.EstadoImagenologia),
                actualizada,
                estudio.FechaSolicitudUtc,
                estudio.FechaUltimaConsultaUtc));
        }
    }

    private async Task ActualizarInsumosAsync(
        string folioIngreso,
        List<SolicitudExternaEstadoDto> filas,
        List<string> avisos,
        CancellationToken cancellationToken)
    {
        var requisiciones = await _requisiciones.ListarPorFolioIngresoAsync(folioIngreso, cancellationToken);
        var disponible = true;

        foreach (var requisicion in requisiciones)
        {
            var folioAlmacen = requisicion.FolioAlmacen;
            var actualizada = false;

            if (disponible && !string.IsNullOrWhiteSpace(folioAlmacen))
            {
                try
                {
                    var seguimiento = await _almacen.ConsultarSeguimientoAsync(folioAlmacen, cancellationToken);

                    if (seguimiento is null)
                    {
                        avisos.Add($"Almacén no reconoce el folio {folioAlmacen}.");
                    }
                    else
                    {
                        // Misma mezcla de partidas que el seguimiento de CU21.
                        var partidas = ActualizarSeguimientoInsumosHandler.Mezclar(requisicion.Partidas, seguimiento);
                        var comprobantes = seguimiento.Comprobantes.Where(c => !string.IsNullOrWhiteSpace(c)).Distinct().ToList();
                        var ahora = DateTimeOffset.UtcNow;

                        await _requisiciones.ActualizarSeguimientoAsync(
                            requisicion.Id, seguimiento.Estado, partidas, comprobantes, ahora, cancellationToken);

                        requisicion.EstadoAlmacen = seguimiento.Estado;
                        requisicion.Partidas.Clear();
                        requisicion.Partidas.AddRange(partidas);
                        requisicion.FechaUltimaConsultaUtc = ahora;
                        actualizada = true;
                    }
                }
                catch (Exception ex) when (FallosModuloExterno.EsFalloTransitorio(ex, cancellationToken))
                {
                    disponible = false;
                    avisos.Add(AvisoNoResponde("Almacén"));
                }
            }

            var solicitadas = requisicion.Partidas.Sum(p => p.Solicitada);
            var entregadas = requisicion.Partidas.Sum(p => p.Entregada);

            filas.Add(new SolicitudExternaEstadoDto(
                DepartamentoExterno.Almacen,
                $"Insumos: {requisicion.Partidas.Count} partida(s), {entregadas} de {solicitadas} piezas entregadas",
                folioAlmacen,
                requisicion.EstadoAlmacen,
                CodigosAlmacen.AEstadoGenerico(requisicion.EstadoAlmacen),
                null,
                EsPendienteEnvio(requisicion.EstadoAlmacen),
                actualizada,
                requisicion.FechaSolicitudUtc,
                requisicion.FechaUltimaConsultaUtc));
        }
    }

    private async Task ActualizarRecetasAsync(
        IngresoUrgencias ingreso,
        List<SolicitudExternaEstadoDto> filas,
        List<string> avisos,
        CancellationToken cancellationToken)
    {
        var disponible = true;

        foreach (var receta in ingreso.Recetas)
        {
            var folioFarmacia = receta.FolioFarmacia;
            var actualizada = false;

            if (disponible && !string.IsNullOrWhiteSpace(folioFarmacia))
            {
                try
                {
                    var acuse = await _farmacia.ConsultarRecetaAsync(folioFarmacia, cancellationToken);

                    if (acuse is null)
                    {
                        avisos.Add($"Farmacia no reconoce el folio {folioFarmacia}.");
                    }
                    else
                    {
                        var surtido = SurtidoDesde(acuse, receta.Surtido);
                        var ahora = DateTimeOffset.UtcNow;

                        await _registroClinico.ActualizarEstadoRecetaAsync(
                            ingreso.Id, receta.Id, folioFarmacia, acuse.Estado, acuse.Mensaje, surtido, ahora, cancellationToken);

                        receta.EstadoFarmacia = acuse.Estado;
                        receta.MensajeFarmacia = acuse.Mensaje;
                        receta.Surtido = surtido;
                        receta.FechaUltimaActualizacionUtc = ahora;
                        actualizada = true;
                    }
                }
                catch (Exception ex) when (FallosModuloExterno.EsFalloTransitorio(ex, cancellationToken))
                {
                    disponible = false;
                    avisos.Add(AvisoNoResponde("Farmacia"));
                }
            }

            filas.Add(new SolicitudExternaEstadoDto(
                DepartamentoExterno.Farmacia,
                $"Receta: {string.Join(", ", receta.Partidas.Select(p => p.Descripcion))}",
                folioFarmacia,
                receta.EstadoFarmacia,
                CodigosFarmacia.AEstadoGenerico(receta.EstadoFarmacia),
                receta.MensajeFarmacia,
                EsPendienteEnvio(receta.EstadoFarmacia),
                actualizada,
                receta.FechaPrescripcionUtc,
                receta.FechaUltimaActualizacionUtc));
        }
    }

    // Si Farmacia no manda partidas, se conserva lo surtido que ya se tenía.
    private static List<PartidaSurtida> SurtidoDesde(AcuseRecetaFarmacia acuse, List<PartidaSurtida> actual) =>
        acuse.Partidas.Count == 0
            ? actual
            : acuse.Partidas
                .Select(p => new PartidaSurtida
                {
                    ClaveCuadroBasico = p.ClaveCuadroBasico,
                    Solicitada = p.Solicitada,
                    Surtida = p.Surtida
                })
                .ToList();

    private static void AgregarTraslado(IngresoUrgencias ingreso, List<SolicitudExternaEstadoDto> filas)
    {
        if (ingreso.TrasladoSolicitado is not { } traslado)
        {
            return;
        }

        var descripcion = traslado.Destino == DepartamentoExterno.PisoHospitalario
            ? "Traslado a Piso Hospitalario"
            : "Solicitud de cirugía en Quirófano";

        filas.Add(new SolicitudExternaEstadoDto(
            traslado.Destino,
            descripcion,
            traslado.FolioSolicitudExterna,
            traslado.Estado,
            TraducirEstadoTraslado(traslado.Estado, traslado.Pendiente),
            null,
            traslado.Pendiente,
            Actualizada: !traslado.Pendiente,
            traslado.FechaSolicitudUtc,
            traslado.Pendiente ? null : traslado.FechaSolicitudUtc));
    }

    private static EstadoSolicitud TraducirEstadoTraslado(string? estado, bool pendiente)
    {
        if (pendiente || string.IsNullOrWhiteSpace(estado))
        {
            return EstadoSolicitud.Pendiente;
        }

        return estado.Trim().ToUpperInvariant() switch
        {
            "REALIZADA" or "COMPLETADA" or "INGRESADO" or "ATENDIDA" => EstadoSolicitud.Atendida,
            "RECHAZADA" or "CANCELADA" => EstadoSolicitud.Rechazada,
            "SOLICITADA" or "PENDIENTE" or "EN_ESPERA" or "PENDIENTE_ENVIO" => EstadoSolicitud.Pendiente,
            _ => EstadoSolicitud.Aceptada
        };
    }

    // Los cuatro módulos usan el mismo texto "PENDIENTE_ENVIO" para lo que no se pudo enviar.
    private static bool EsPendienteEnvio(string? estado) =>
        string.Equals(estado, CodigosFarmacia.EstadoPendienteEnvio, StringComparison.OrdinalIgnoreCase);

    private static string AvisoNoResponde(string modulo) =>
        $"{modulo} no respondió: se muestra el último estado conocido.";
}
