using Urgencias.Domain.Enums;

namespace Urgencias.Application.ModulosExternos.Contratos;

/// <summary>
/// Estado de una solicitud según el otro módulo (lo usa CU23).
/// Resultado solo aplica cuando el módulo entrega algo, por ejemplo la interpretación de un estudio.
/// </summary>
public sealed record EstadoSolicitudExterna(
    string FolioExterno,
    EstadoSolicitud Estado,
    string? Resultado,
    DateTimeOffset ActualizadoEn);
