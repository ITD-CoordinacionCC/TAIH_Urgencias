namespace Urgencias.Domain.Enums;

/// <summary>
/// Componentes sanguíneos del catálogo de Banco de Sangre (v0.3.0). Quirófano usa el mismo catálogo.
/// Los códigos que viajan entre módulos están en CodigosBancoSangre.
/// </summary>
public enum ComponenteSanguineo
{
    Eritrocitos = 1,
    PlasmaFrescoCongelado = 2,
    Plaquetas = 3,
    Crioprecipitado = 4
}
