namespace Urgencias.Domain.Enums;

/// <summary>
/// Motivo de egreso de urgencias (CU26). En el JSON hacia Expediente viaja como
/// ALTA_DOMICILIO, TRASLADO_PISO, TRASLADO_QUIROFANO, REFERENCIA_OTRA_UNIDAD, ALTA_VOLUNTARIA o DEFUNCION.
/// </summary>
public enum TipoEgreso
{
    AltaDomicilio = 1,
    TrasladoPiso = 2,
    TrasladoQuirofano = 3,
    ReferenciaOtraUnidad = 4,
    AltaVoluntaria = 5,
    Defuncion = 6
}
