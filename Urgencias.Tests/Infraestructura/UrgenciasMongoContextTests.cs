using Microsoft.Extensions.Options;
using MongoDB.Driver;
using Urgencias.Domain.Entidades;
using Urgencias.Infrastructure.Persistencia;
using Xunit;

namespace Urgencias.Tests.Infraestructura;

/// <summary>
/// Réplicas (punto 2 del proyecto): las escrituras van al Primario con mayoría y las consultas
/// a los Secundarios. No necesita MongoDB encendido: solo revisa la configuración de las colecciones.
/// </summary>
public sealed class UrgenciasMongoContextTests
{
    [Fact]
    public void Contexto_EscribeEnElPrimarioConMayoriaYLeeDeLosSecundarios()
    {
        using var cliente = new MongoClient("mongodb://127.0.0.1:27017/?directConnection=true");
        var contexto = new UrgenciasMongoContext(cliente, Options.Create(new MongoOpciones()));

        var escritura = contexto.ObtenerColeccionEscritura<IngresoUrgencias>("ingresos_urgencias");
        var lectura = contexto.ObtenerColeccionLectura<IngresoUrgencias>("ingresos_urgencias");

        Assert.Equal(ReadPreference.Primary, escritura.Settings.ReadPreference);
        Assert.Equal(WriteConcern.WMajority, escritura.Settings.WriteConcern);
        Assert.Equal(ReadPreference.SecondaryPreferred, lectura.Settings.ReadPreference);
        Assert.Equal("urgencias_issste", escritura.Database.DatabaseNamespace.DatabaseName);
    }
}
