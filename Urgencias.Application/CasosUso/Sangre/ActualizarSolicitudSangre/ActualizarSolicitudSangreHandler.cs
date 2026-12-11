using MediatR;
using Urgencias.Application.CasosUso.Sangre.SolicitarSangreEstabilizacion;
using Urgencias.Application.Comun;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Entidades;

namespace Urgencias.Application.CasosUso.Sangre.ActualizarSolicitudSangre;

public sealed class ActualizarSolicitudSangreHandler
    : IRequestHandler<ActualizarSolicitudSangreCommand, Resultado<SolicitudSangreResponse>>
{
    private readonly IIngresoUrgenciasRepositorio _ingresoRepositorio;
    private readonly IRegistroClinicoRepositorio _registroClinicoRepositorio;
    private readonly IBancoDeSangreCliente _bancoDeSangre;

    public ActualizarSolicitudSangreHandler(
        IIngresoUrgenciasRepositorio ingresoRepositorio,
        IRegistroClinicoRepositorio registroClinicoRepositorio,
        IBancoDeSangreCliente bancoDeSangre)
    {
        _ingresoRepositorio = ingresoRepositorio;
        _registroClinicoRepositorio = registroClinicoRepositorio;
        _bancoDeSangre = bancoDeSangre;
    }

    public async Task<Resultado<SolicitudSangreResponse>> Handle(
        ActualizarSolicitudSangreCommand request,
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

        var solicitud = ingreso.SolicitudesSangre.Find(s =>
            string.Equals(s.FolioBancoSangre, folioBanco, StringComparison.OrdinalIgnoreCase));

        if (solicitud is null)
        {
            return Resultado<SolicitudSangreResponse>.Fallo(
                "SOLICITUD_SANGRE_NO_ENCONTRADA",
                $"El folio de Banco '{folioBanco}' no pertenece a este ingreso.");
        }

        try
        {
            var estado = await _bancoDeSangre.ConsultarSolicitudAsync(folioBanco, cancellationToken);

            if (estado is null)
            {
                return Resultado<SolicitudSangreResponse>.Fallo(
                    "SOLICITUD_SANGRE_NO_ENCONTRADA",
                    $"Banco de Sangre no reconoce el folio '{folioBanco}'.");
            }

            var entregadas = CalcularEntregadas(solicitud, estado);

            await _registroClinicoRepositorio.ActualizarEstadoSolicitudSangreAsync(
                ingreso.Id, solicitud.Id, estado.Estado, entregadas, DateTimeOffset.UtcNow, cancellationToken);

            solicitud.EstadoBanco = estado.Estado;
            solicitud.Entregadas = entregadas;

            var avisos = new List<string>();
            if (!string.IsNullOrWhiteSpace(estado.Motivo))
            {
                avisos.Add(estado.Motivo);
            }

            return Resultado<SolicitudSangreResponse>.Ok(
                SolicitudSangreResponse.Desde(folio, solicitud, pendienteEnvio: false, avisos));
        }
        catch (Exception ex) when (FallosModuloExterno.EsFalloTransitorio(ex, cancellationToken))
        {
            return Resultado<SolicitudSangreResponse>.Fallo(
                "BANCO_NO_DISPONIBLE",
                "Banco de Sangre no respondió. Se conserva el último estado conocido; intenta más tarde.");
        }
    }

    /// <summary>
    /// Suposición: si Banco no informa unidades y dice "entregada", se entregaron completas las unidades solicitadas.
    /// La usan CU15 (seguimiento) y CU23.
    /// </summary>
    public static int CalcularEntregadas(SolicitudSangreEstabilizacion solicitud, EstadoSolicitudSangreDto estado)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        ArgumentNullException.ThrowIfNull(estado);

        var entregadas = estado.Entregadas
            ?? (string.Equals(estado.Estado, CodigosBancoSangre.EstadoEntregada, StringComparison.OrdinalIgnoreCase)
                ? solicitud.Solicitadas
                : solicitud.Entregadas);

        return Math.Max(entregadas, 0);
    }
}
