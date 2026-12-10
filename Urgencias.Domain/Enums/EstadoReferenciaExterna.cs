namespace Urgencias.Domain.Enums;

/// <summary>
/// Estados oficiales de una referencia recibida desde Consulta Externa (CU30).
/// </summary>
public enum EstadoReferenciaExterna
{
    SOLICITADA = 1,
    RECIBIDA = 2,
    RECHAZADA = 3
}
