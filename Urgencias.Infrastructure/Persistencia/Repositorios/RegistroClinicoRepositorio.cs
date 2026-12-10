using MongoDB.Driver;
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
}