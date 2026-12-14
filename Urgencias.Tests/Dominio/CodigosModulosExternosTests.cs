using Urgencias.Domain.Comun;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.Dominio;

/// <summary>
/// Traducción entre los enums de Urgencias y los códigos que viajan a Almacén, Imagenología y Banco de Sangre,
/// y de los estados de cada módulo al estado genérico que muestra Urgencias.
/// </summary>
public sealed class CodigosModulosExternosTests
{
    // ---------- Almacén ----------

    [Theory]
    [InlineData(PrioridadInsumos.Normal, "NORMAL")]
    [InlineData(PrioridadInsumos.Urgente, "URGENTE")]
    public void Almacen_DePrioridad_TraduceAlCodigoDelModulo(PrioridadInsumos prioridad, string esperado)
    {
        Assert.Equal(esperado, CodigosAlmacen.DePrioridad(prioridad));
    }

    [Fact]
    public void Almacen_DePrioridad_FueraDeCatalogo_Lanza()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CodigosAlmacen.DePrioridad((PrioridadInsumos)99));
    }

    [Theory]
    [InlineData("SURTIDA", true)]
    [InlineData("recibida", true)]
    [InlineData("SURTIDA_PARCIAL", false)]
    [InlineData("EN_SURTIDO", false)]
    [InlineData(null, false)]
    public void Almacen_EsSurtidaCompleta(string? estado, bool esperado)
    {
        Assert.Equal(esperado, CodigosAlmacen.EsSurtidaCompleta(estado));
    }

    [Theory]
    [InlineData("SURTIDA", EstadoSolicitud.Atendida)]
    [InlineData("recibida", EstadoSolicitud.Atendida)]
    [InlineData("RECHAZADA", EstadoSolicitud.Rechazada)]
    [InlineData("cancelada", EstadoSolicitud.Rechazada)]
    [InlineData("PENDIENTE_ENVIO", EstadoSolicitud.Pendiente)]
    [InlineData("", EstadoSolicitud.Pendiente)]
    [InlineData(null, EstadoSolicitud.Pendiente)]
    [InlineData("SOLICITADA", EstadoSolicitud.Pendiente)]
    [InlineData("AUTORIZADA", EstadoSolicitud.Aceptada)]
    [InlineData("EN_SURTIDO", EstadoSolicitud.Aceptada)]
    [InlineData("SURTIDA_PARCIAL", EstadoSolicitud.Aceptada)]
    public void Almacen_AEstadoGenerico(string? estado, EstadoSolicitud esperado)
    {
        Assert.Equal(esperado, CodigosAlmacen.AEstadoGenerico(estado));
    }

    // ---------- Imagenología ----------

    [Theory]
    [InlineData(TipoEstudioImagen.Radiografia, "RADIOGRAFIA")]
    [InlineData(TipoEstudioImagen.RadiografiaPortatil, "RADIOGRAFIA_PORTATIL")]
    [InlineData(TipoEstudioImagen.Fluoroscopia, "FLUOROSCOPIA")]
    [InlineData(TipoEstudioImagen.Ultrasonido, "ULTRASONIDO")]
    [InlineData(TipoEstudioImagen.Tomografia, "TOMOGRAFIA")]
    [InlineData(TipoEstudioImagen.Resonancia, "RESONANCIA")]
    public void Imagenologia_DeEstudio_TraduceAlCodigoDelModulo(TipoEstudioImagen estudio, string esperado)
    {
        Assert.Equal(esperado, CodigosImagenologia.DeEstudio(estudio));
    }

    [Theory]
    [InlineData(PrioridadEstudioImagen.Normal, "NORMAL")]
    [InlineData(PrioridadEstudioImagen.Urgente, "URGENTE")]
    public void Imagenologia_DePrioridad_TraduceAlCodigoDelModulo(PrioridadEstudioImagen prioridad, string esperado)
    {
        Assert.Equal(esperado, CodigosImagenologia.DePrioridad(prioridad));
    }

    [Fact]
    public void Imagenologia_ValoresFueraDeCatalogo_Lanzan()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CodigosImagenologia.DeEstudio((TipoEstudioImagen)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => CodigosImagenologia.DePrioridad((PrioridadEstudioImagen)99));
    }

    [Theory]
    [InlineData("INFORMADA", EstadoSolicitud.Atendida)]
    [InlineData("cancelada", EstadoSolicitud.Rechazada)]
    [InlineData("RECHAZADA", EstadoSolicitud.Rechazada)]
    [InlineData("PENDIENTE_ENVIO", EstadoSolicitud.Pendiente)]
    [InlineData("", EstadoSolicitud.Pendiente)]
    [InlineData(null, EstadoSolicitud.Pendiente)]
    [InlineData("SOLICITADA", EstadoSolicitud.Pendiente)]
    [InlineData("PROGRAMADA", EstadoSolicitud.Aceptada)]
    [InlineData("EN_SALA", EstadoSolicitud.Aceptada)]
    [InlineData("realizada", EstadoSolicitud.Aceptada)]
    public void Imagenologia_AEstadoGenerico(string? estado, EstadoSolicitud esperado)
    {
        Assert.Equal(esperado, CodigosImagenologia.AEstadoGenerico(estado));
    }

    // ---------- Banco de Sangre ----------

    [Theory]
    [InlineData(ComponenteSanguineo.Eritrocitos, "ERITROCITOS")]
    [InlineData(ComponenteSanguineo.PlasmaFrescoCongelado, "PLASMA_FRESCO_CONGELADO")]
    [InlineData(ComponenteSanguineo.Plaquetas, "PLAQUETAS")]
    [InlineData(ComponenteSanguineo.Crioprecipitado, "CRIOPRECIPITADO")]
    public void BancoSangre_DeComponente_TraduceAlCodigoDelModulo(ComponenteSanguineo componente, string esperado)
    {
        Assert.Equal(esperado, CodigosBancoSangre.DeComponente(componente));
    }

    [Theory]
    [InlineData(PrioridadSangre.Normal, "NORMAL")]
    [InlineData(PrioridadSangre.Urgente, "URGENTE")]
    public void BancoSangre_DePrioridad_TraduceAlCodigoDelModulo(PrioridadSangre prioridad, string esperado)
    {
        Assert.Equal(esperado, CodigosBancoSangre.DePrioridad(prioridad));
    }

    [Fact]
    public void BancoSangre_ValoresFueraDeCatalogo_Lanzan()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CodigosBancoSangre.DeComponente((ComponenteSanguineo)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => CodigosBancoSangre.DePrioridad((PrioridadSangre)99));
    }

    [Theory]
    [InlineData(null, EstadoSolicitud.Pendiente)]
    [InlineData("   ", EstadoSolicitud.Pendiente)]
    [InlineData("pendiente_envio", EstadoSolicitud.Pendiente)]
    [InlineData("ENTREGADA", EstadoSolicitud.Atendida)]
    [InlineData("rechazada", EstadoSolicitud.Rechazada)]
    [InlineData("CANCELADA", EstadoSolicitud.Rechazada)]
    [InlineData("recibida", EstadoSolicitud.Pendiente)]
    [InlineData("en_revision", EstadoSolicitud.Pendiente)]
    [InlineData("requiere_correccion", EstadoSolicitud.Pendiente)]
    [InlineData("en_atencion", EstadoSolicitud.Aceptada)]
    public void BancoSangre_AEstadoGenerico(string? estado, EstadoSolicitud esperado)
    {
        Assert.Equal(esperado, CodigosBancoSangre.AEstadoGenerico(estado));
    }

    [Theory]
    [InlineData("rechazada", true)]
    [InlineData("Cancelada", true)]
    [InlineData("entregada", false)]
    [InlineData(null, false)]
    public void BancoSangre_EsEstadoCerrado(string? estado, bool esperado)
    {
        Assert.Equal(esperado, CodigosBancoSangre.EsEstadoCerrado(estado));
    }
}
