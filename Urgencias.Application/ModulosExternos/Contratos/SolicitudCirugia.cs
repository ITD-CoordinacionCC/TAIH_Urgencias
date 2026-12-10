using Urgencias.Domain.Enums;

namespace Urgencias.Application.ModulosExternos.Contratos;

/// <summary>
/// Valores de componenteSangre aceptados por Quirófano en su solicitud de cirugía (contrato URG-QX).
/// [Pendiente]: Banco de Sangre usa ERITROCITOS/PLAQUETAS; se pidió a Quirófano alinear su catálogo.
/// </summary>
public static class CatalogoSangreQuirofano
{
    public static readonly IReadOnlySet<string> Componentes = new HashSet<string>(StringComparer.Ordinal)
    {
        "CONCENTRADO_ERITROCITARIO",
        "PLASMA_FRESCO_CONGELADO",
        "CONCENTRADO_PLAQUETARIO",
        "CRIOPRECIPITADO"
    };
}

/// <summary>
/// Sangre que Urgencias ya pidió a Banco de Sangre para estabilizar al paciente (CU15).
/// Se informa a Quirófano en el traspaso para que no se duplique (acuerdo con Banco de Sangre).
/// Campo opcional propuesto a Quirófano: si no lo conocen, lo ignoran.
/// </summary>
public sealed record SangreEstabilizacion(
    string FolioBancoSangre,
    string Componente,
    int Solicitadas,
    int Entregadas,
    int Pendientes);

/// <summary>
/// Lo que Urgencias manda a Quirófano (CU24). Campos según INTEGRACION-URGENCIAS (versión acordada).
/// ClaveOrigen identifica este pedido: se genera una vez y se reutiliza en cada reintento.
/// </summary>
public sealed record SolicitudCirugia(
    Guid ClaveOrigen,
    string FolioReferencia,
    Guid PacienteUuid,
    Guid MedicoSolicitanteUuid,
    string ClaveProcedimiento,
    string Diagnostico,
    string Cie10,
    TipoCirugia TipoCirugia,
    int? EdadPaciente,
    bool? PacienteEmbarazada,
    bool RequiereSangre,
    string? ComponenteSangre,
    int? UnidadesSangre,
    IReadOnlyList<SangreEstabilizacion> SangreEstabilizacion);

/// <summary>Respuesta de Quirófano al recibir la solicitud (201, o 200 si es un reenvío).</summary>
public sealed record AcuseSolicitudCirugia(
    string FolioSolicitud,
    string Estado,
    DateTime? FechaSolicitud,
    IReadOnlyList<string> Avisos);

/// <summary>Procedimiento del catálogo de Quirófano (GET /api/externa/v1/procedimientos).</summary>
public sealed record ProcedimientoQuirurgicoDto(
    string ClaveProcedimiento,
    string Nombre,
    string Especialidad,
    int DuracionMinutos);

/// <summary>Cirugía programada dentro del estado de la solicitud (null mientras no se programe).</summary>
public sealed record CirugiaProgramadaDto(
    string FolioCirugia,
    string Estado,
    string? ClaveSala,
    DateTime? InicioProgramado,
    DateTime? FinProgramado);

/// <summary>
/// Estado de una solicitud de cirugía según Quirófano.
/// Estados: SOLICITADA, PROGRAMADA, RECHAZADA (con motivo) y CANCELADA.
/// </summary>
public sealed record EstadoSolicitudCirugiaDto(
    string FolioSolicitud,
    string? FolioReferencia,
    string Estado,
    string? MotivoRechazo,
    CirugiaProgramadaDto? Cirugia);
