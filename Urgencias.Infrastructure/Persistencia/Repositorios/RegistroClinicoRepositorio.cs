using MongoDB.Driver;
using MongoDB.Driver.Linq;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Infrastructure.Persistencia.Repositorios;

/// <summary>
/// Escrituras clínicas atómicas sobre la colección "ingresos_urgencias"
/// No reemplaza el documento completo: cada operación cambia solo su parte ($set / $push),
/// con filtros fuertemente tipados (sin JSON armado con datos del usuario).
/// </summary>
public sealed class RegistroClinicoRepositorio : IRegistroClinicoRepositorio
{
    // Misma colección que IngresoUrgenciasRepositorio.
    private const string NombreColeccion = "ingresos_urgencias";

    private readonly IMongoCollection<IngresoUrgencias> _coleccionEscritura;

    public RegistroClinicoRepositorio(UrgenciasMongoContext context)
    {
        _coleccionEscritura = context.ObtenerColeccionEscritura<IngresoUrgencias>(NombreColeccion);
    }

    public async Task<bool> IniciarValoracionAsync(
        Guid ingresoId,
        ValoracionMedica valoracion,
        GrupoSanguineo? grupoSanguineo,
        FactorRh? factorRh,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(valoracion);

        // Solo cambia si sigue "En espera de atención": si dos médicos la inician a la vez, gana uno.
        var filtro = Builders<IngresoUrgencias>.Filter.And(
            Builders<IngresoUrgencias>.Filter.Eq(i => i.Id, ingresoId),
            Builders<IngresoUrgencias>.Filter.Eq(i => i.Estado, EstadoIngresoUrgencias.EnEsperaDeAtencion));

        var actualizacion = Builders<IngresoUrgencias>.Update
            .Set(i => i.Estado, EstadoIngresoUrgencias.EnAtencion)
            .Set(i => i.Valoracion, valoracion);

        if (grupoSanguineo.HasValue)
        {
            actualizacion = actualizacion.Set(i => i.GrupoSanguineo, grupoSanguineo);
        }

        if (factorRh.HasValue)
        {
            actualizacion = actualizacion.Set(i => i.FactorRh, factorRh);
        }

        var resultado = await _coleccionEscritura.UpdateOneAsync(filtro, actualizacion, cancellationToken: cancellationToken);
        return resultado.MatchedCount > 0;
    }

    public async Task<bool> AgregarDiagnosticoAsync(
        Guid ingresoId,
        RegistroDiagnostico diagnostico,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(diagnostico);

        var filtro = Builders<IngresoUrgencias>.Filter.And(
            Builders<IngresoUrgencias>.Filter.Eq(i => i.Id, ingresoId),
            Builders<IngresoUrgencias>.Filter.Ne(i => i.Estado, EstadoIngresoUrgencias.Egresado));

        var actualizacion = Builders<IngresoUrgencias>.Update.Push(i => i.Diagnosticos, diagnostico);

        var resultado = await _coleccionEscritura.UpdateOneAsync(filtro, actualizacion, cancellationToken: cancellationToken);
        return resultado.MatchedCount > 0;
    }

    public async Task<bool> RegistrarNotaInicialAsync(
        Guid ingresoId,
        NotaInicialUrgencias nota,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(nota);

        // Solo se guarda si todavía no hay nota inicial: dos médicos al mismo tiempo no la duplican.
        var filtro = Builders<IngresoUrgencias>.Filter.And(
            Builders<IngresoUrgencias>.Filter.Eq(i => i.Id, ingresoId),
            Builders<IngresoUrgencias>.Filter.Eq(i => i.Estado, EstadoIngresoUrgencias.EnAtencion),
            Builders<IngresoUrgencias>.Filter.Eq(i => i.NotaInicial, null));

        var actualizacion = Builders<IngresoUrgencias>.Update.Set(i => i.NotaInicial, nota);

        var resultado = await _coleccionEscritura.UpdateOneAsync(filtro, actualizacion, cancellationToken: cancellationToken);
        return resultado.MatchedCount > 0;
    }

    public async Task<bool> AgregarManiobraAsync(
        Guid ingresoId,
        RegistroManiobraEstabilizacion maniobra,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(maniobra);

        var filtro = Builders<IngresoUrgencias>.Filter.And(
            Builders<IngresoUrgencias>.Filter.Eq(i => i.Id, ingresoId),
            Builders<IngresoUrgencias>.Filter.Ne(i => i.Estado, EstadoIngresoUrgencias.Egresado));

        var actualizacion = Builders<IngresoUrgencias>.Update.Push(i => i.Maniobras, maniobra);

        var resultado = await _coleccionEscritura.UpdateOneAsync(filtro, actualizacion, cancellationToken: cancellationToken);
        return resultado.MatchedCount > 0;
    }

    public async Task<bool> AgregarNotaEvolucionAsync(
        Guid ingresoId,
        NotaEvolucion nota,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(nota);

        // Solo mientras el paciente sigue "En atención": un folio egresado ya no recibe notas.
        var filtro = Builders<IngresoUrgencias>.Filter.And(
            Builders<IngresoUrgencias>.Filter.Eq(i => i.Id, ingresoId),
            Builders<IngresoUrgencias>.Filter.Eq(i => i.Estado, EstadoIngresoUrgencias.EnAtencion));

        var actualizacion = Builders<IngresoUrgencias>.Update.Push(i => i.NotasEvolucion, nota);

        var resultado = await _coleccionEscritura.UpdateOneAsync(filtro, actualizacion, cancellationToken: cancellationToken);
        return resultado.MatchedCount > 0;
    }

    public async Task<bool> RegistrarEgresoAsync(
        Guid ingresoId,
        EgresoUrgencias egreso,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(egreso);

        // Estado y datos del egreso en una sola operación: si dos médicos egresan a la vez, solo gana uno.
        var filtro = Builders<IngresoUrgencias>.Filter.And(
            Builders<IngresoUrgencias>.Filter.Eq(i => i.Id, ingresoId),
            Builders<IngresoUrgencias>.Filter.Ne(i => i.Estado, EstadoIngresoUrgencias.Egresado));

        var actualizacion = Builders<IngresoUrgencias>.Update
            .Set(i => i.Estado, EstadoIngresoUrgencias.Egresado)
            .Set(i => i.Egreso, egreso);

        var resultado = await _coleccionEscritura.UpdateOneAsync(filtro, actualizacion, cancellationToken: cancellationToken);
        return resultado.MatchedCount > 0;
    }

    public async Task<bool> ActualizarEnvioReporteAsync(
        Guid ingresoId,
        string estadoEnvio,
        string? folioDocumento,
        string? motivoRechazo,
        DateTimeOffset fechaIntentoUtc,
        CancellationToken cancellationToken = default)
    {
        var filtro = Builders<IngresoUrgencias>.Filter.And(
            Builders<IngresoUrgencias>.Filter.Eq(i => i.Id, ingresoId),
            Builders<IngresoUrgencias>.Filter.Ne(i => i.Egreso, null));

        var actualizacion = Builders<IngresoUrgencias>.Update
            .Set(i => i.Egreso!.EstadoEnvioReporte, estadoEnvio)
            .Set(i => i.Egreso!.FolioDocumentoExpediente, folioDocumento)
            .Set(i => i.Egreso!.MotivoRechazoReporte, motivoRechazo)
            .Set(i => i.Egreso!.FechaUltimoEnvioUtc, fechaIntentoUtc);

        var resultado = await _coleccionEscritura.UpdateOneAsync(filtro, actualizacion, cancellationToken: cancellationToken);
        return resultado.MatchedCount > 0;
    }

    public async Task<bool> AgregarProcedimientoAsync(
        Guid ingresoId,
        RegistroProcedimiento procedimiento,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(procedimiento);

        var filtro = Builders<IngresoUrgencias>.Filter.And(
            Builders<IngresoUrgencias>.Filter.Eq(i => i.Id, ingresoId),
            Builders<IngresoUrgencias>.Filter.Eq(i => i.Estado, EstadoIngresoUrgencias.EnAtencion));

        var actualizacion = Builders<IngresoUrgencias>.Update.Push(i => i.Procedimientos, procedimiento);

        var resultado = await _coleccionEscritura.UpdateOneAsync(filtro, actualizacion, cancellationToken: cancellationToken);
        return resultado.MatchedCount > 0;
    }

    public async Task<bool> AgregarSolicitudSangreAsync(
        Guid ingresoId,
        SolicitudSangreEstabilizacion solicitud,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);

        var filtro = Builders<IngresoUrgencias>.Filter.And(
            Builders<IngresoUrgencias>.Filter.Eq(i => i.Id, ingresoId),
            Builders<IngresoUrgencias>.Filter.Ne(i => i.Estado, EstadoIngresoUrgencias.Egresado));

        var actualizacion = Builders<IngresoUrgencias>.Update.Push(i => i.SolicitudesSangre, solicitud);

        var resultado = await _coleccionEscritura.UpdateOneAsync(filtro, actualizacion, cancellationToken: cancellationToken);
        return resultado.MatchedCount > 0;
    }

    public async Task<bool> ConfirmarEnvioSolicitudSangreAsync(
        Guid ingresoId,
        Guid solicitudId,
        string folioBancoSangre,
        string estadoBanco,
        CancellationToken cancellationToken = default)
    {
        // FirstMatchingElement() es el operador posicional "$": solo cambia la solicitud que hizo match.
        var actualizacion = Builders<IngresoUrgencias>.Update
            .Set(i => i.SolicitudesSangre.FirstMatchingElement().FolioBancoSangre, folioBancoSangre)
            .Set(i => i.SolicitudesSangre.FirstMatchingElement().EstadoBanco, estadoBanco);

        var resultado = await _coleccionEscritura.UpdateOneAsync(
            FiltroSolicitudSangre(ingresoId, solicitudId), actualizacion, cancellationToken: cancellationToken);
        return resultado.MatchedCount > 0;
    }

    public async Task<bool> RegistrarAdicionalSangreAsync(
        Guid ingresoId,
        Guid solicitudId,
        Guid uidAdicional,
        int cantidad,
        string estadoBanco,
        CancellationToken cancellationToken = default)
    {
        var actualizacion = Builders<IngresoUrgencias>.Update
            .Inc(i => i.SolicitudesSangre.FirstMatchingElement().Solicitadas, cantidad)
            .Push(i => i.SolicitudesSangre.FirstMatchingElement().UidsAdicionales, uidAdicional)
            .Set(i => i.SolicitudesSangre.FirstMatchingElement().EstadoBanco, estadoBanco);

        var resultado = await _coleccionEscritura.UpdateOneAsync(
            FiltroSolicitudSangre(ingresoId, solicitudId), actualizacion, cancellationToken: cancellationToken);
        return resultado.MatchedCount > 0;
    }

    public async Task<bool> ActualizarEstadoSolicitudSangreAsync(
        Guid ingresoId,
        Guid solicitudId,
        string estadoBanco,
        int entregadas,
        DateTimeOffset fechaConsultaUtc,
        CancellationToken cancellationToken = default)
    {
        var actualizacion = Builders<IngresoUrgencias>.Update
            .Set(i => i.SolicitudesSangre.FirstMatchingElement().EstadoBanco, estadoBanco)
            .Set(i => i.SolicitudesSangre.FirstMatchingElement().Entregadas, entregadas)
            .Set(i => i.SolicitudesSangre.FirstMatchingElement().FechaUltimaConsultaUtc, fechaConsultaUtc);

        var resultado = await _coleccionEscritura.UpdateOneAsync(
            FiltroSolicitudSangre(ingresoId, solicitudId), actualizacion, cancellationToken: cancellationToken);
        return resultado.MatchedCount > 0;
    }

    public async Task<bool> AgregarAdministracionMedicamentoAsync(
        Guid ingresoId,
        RegistroAdministracionMedicamento administracion,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(administracion);

        var filtro = Builders<IngresoUrgencias>.Filter.And(
            Builders<IngresoUrgencias>.Filter.Eq(i => i.Id, ingresoId),
            Builders<IngresoUrgencias>.Filter.Ne(i => i.Estado, EstadoIngresoUrgencias.Egresado));

        var actualizacion = Builders<IngresoUrgencias>.Update.Push(i => i.AdministracionesMedicamento, administracion);

        var resultado = await _coleccionEscritura.UpdateOneAsync(filtro, actualizacion, cancellationToken: cancellationToken);
        return resultado.MatchedCount > 0;
    }

    public async Task<bool> AgregarRecetaAsync(
        Guid ingresoId,
        RecetaUrgencias receta,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(receta);

        var filtro = Builders<IngresoUrgencias>.Filter.And(
            Builders<IngresoUrgencias>.Filter.Eq(i => i.Id, ingresoId),
            Builders<IngresoUrgencias>.Filter.Ne(i => i.Estado, EstadoIngresoUrgencias.Egresado));

        var actualizacion = Builders<IngresoUrgencias>.Update.Push(i => i.Recetas, receta);

        var resultado = await _coleccionEscritura.UpdateOneAsync(filtro, actualizacion, cancellationToken: cancellationToken);
        return resultado.MatchedCount > 0;
    }

    public async Task<bool> ActualizarEstadoRecetaAsync(
        Guid ingresoId,
        Guid recetaId,
        string? folioFarmacia,
        string estado,
        string? mensaje,
        IReadOnlyList<PartidaSurtida> surtido,
        DateTimeOffset fechaUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(surtido);

        var filtro = Builders<IngresoUrgencias>.Filter.And(
            Builders<IngresoUrgencias>.Filter.Eq(i => i.Id, ingresoId),
            Builders<IngresoUrgencias>.Filter.ElemMatch(i => i.Recetas, r => r.Id == recetaId));

        var actualizacion = Builders<IngresoUrgencias>.Update
            .Set(i => i.Recetas.FirstMatchingElement().FolioFarmacia, folioFarmacia)
            .Set(i => i.Recetas.FirstMatchingElement().EstadoFarmacia, estado)
            .Set(i => i.Recetas.FirstMatchingElement().MensajeFarmacia, mensaje)
            .Set(i => i.Recetas.FirstMatchingElement().Surtido, surtido.ToList())
            .Set(i => i.Recetas.FirstMatchingElement().FechaUltimaActualizacionUtc, fechaUtc);

        var resultado = await _coleccionEscritura.UpdateOneAsync(filtro, actualizacion, cancellationToken: cancellationToken);
        return resultado.MatchedCount > 0;
    }

    public async Task<bool> AgregarSolicitudImagenAsync(
        Guid ingresoId,
        SolicitudEstudioImagenRegistro solicitud,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);

        var filtro = Builders<IngresoUrgencias>.Filter.And(
            Builders<IngresoUrgencias>.Filter.Eq(i => i.Id, ingresoId),
            Builders<IngresoUrgencias>.Filter.Ne(i => i.Estado, EstadoIngresoUrgencias.Egresado));

        var actualizacion = Builders<IngresoUrgencias>.Update.Push(i => i.SolicitudesImagen, solicitud);

        var resultado = await _coleccionEscritura.UpdateOneAsync(filtro, actualizacion, cancellationToken: cancellationToken);
        return resultado.MatchedCount > 0;
    }

    public async Task<bool> ActualizarEstadoSolicitudImagenAsync(
        Guid ingresoId,
        Guid solicitudId,
        string? folioImagenologia,
        string estado,
        string? resultado,
        DateTimeOffset fechaUtc,
        CancellationToken cancellationToken = default)
    {
        var filtro = Builders<IngresoUrgencias>.Filter.And(
            Builders<IngresoUrgencias>.Filter.Eq(i => i.Id, ingresoId),
            Builders<IngresoUrgencias>.Filter.ElemMatch(i => i.SolicitudesImagen, s => s.Id == solicitudId));

        var actualizacion = Builders<IngresoUrgencias>.Update
            .Set(i => i.SolicitudesImagen.FirstMatchingElement().EstadoImagenologia, estado)
            .Set(i => i.SolicitudesImagen.FirstMatchingElement().Resultado, resultado)
            .Set(i => i.SolicitudesImagen.FirstMatchingElement().FechaUltimaConsultaUtc, fechaUtc);

        if (!string.IsNullOrWhiteSpace(folioImagenologia))
        {
            actualizacion = actualizacion.Set(i => i.SolicitudesImagen.FirstMatchingElement().FolioImagenologia, folioImagenologia);
        }

        var respuesta = await _coleccionEscritura.UpdateOneAsync(filtro, actualizacion, cancellationToken: cancellationToken);
        return respuesta.MatchedCount > 0;
    }

    public async Task<bool> AgregarConsentimientoInformadoAsync(
        Guid ingresoId,
        ConsentimientoInformado consentimiento,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(consentimiento);

        var filtro = Builders<IngresoUrgencias>.Filter.And(
            Builders<IngresoUrgencias>.Filter.Eq(i => i.Id, ingresoId),
            Builders<IngresoUrgencias>.Filter.Ne(i => i.Estado, EstadoIngresoUrgencias.Egresado));

        var actualizacion = Builders<IngresoUrgencias>.Update.Push(i => i.ConsentimientosInformados, consentimiento);

        var resultado = await _coleccionEscritura.UpdateOneAsync(filtro, actualizacion, cancellationToken: cancellationToken);
        return resultado.MatchedCount > 0;
    }

    private static FilterDefinition<IngresoUrgencias> FiltroSolicitudSangre(Guid ingresoId, Guid solicitudId) =>
        Builders<IngresoUrgencias>.Filter.And(
            Builders<IngresoUrgencias>.Filter.Eq(i => i.Id, ingresoId),
            Builders<IngresoUrgencias>.Filter.ElemMatch(i => i.SolicitudesSangre, s => s.Id == solicitudId));
}
