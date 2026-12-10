using Urgencias.Domain.Comun;
using Urgencias.Domain.Enums;

namespace Urgencias.Domain.Entidades;

/// <summary>
/// Solicitud de sangre para ESTABILIZACIÓN hecha a Banco de Sangre (CU15).
/// Un componente por solicitud; más unidades del mismo componente van como "adicionales".
/// Por cada folio se guardan componente, solicitadas, entregadas y pendientes para que
/// CU24 los informe a Quirófano (sangreEstabilizacion) y no se pidan dos veces.
/// </summary>
public sealed class SolicitudSangreEstabilizacion
{
    /// <summary>Nuestro uidSolicitudOrigen: se genera una vez y se reutiliza en cada reintento.</summary>
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>Folio que devuelve Banco. Null mientras la solicitud esté PENDIENTE_ENVIO.</summary>
    public string? FolioBancoSangre { get; set; }

    public ComponenteSanguineo Componente { get; init; }
    public PrioridadSangre Prioridad { get; init; }
    public Guid UidTriage { get; init; }

    /// <summary>Unidades pedidas en total (solicitud inicial más adicionales confirmados).</summary>
    public int Solicitadas { get; set; }

    public int Entregadas { get; set; }

    /// <summary>Lo que falta por entregar. Si Banco rechazó o canceló, ya no queda nada pendiente.</summary>
    public int Pendientes => CodigosBancoSangre.EsEstadoCerrado(EstadoBanco)
        ? 0
        : Math.Max(Solicitadas - Entregadas, 0);

    /// <summary>Estado tal cual lo reporta Banco (recibida, en_revision, ...) o PENDIENTE_ENVIO.</summary>
    public string EstadoBanco { get; set; } = CodigosBancoSangre.EstadoPendienteEnvio;

    /// <summary>UID de cada petición de adicionales confirmada por Banco (cada una lleva el suyo).</summary>
    public List<Guid> UidsAdicionales { get; init; } = [];

    public string SolicitadoPor { get; init; } = string.Empty;
    public Guid? PersonalUuid { get; init; }
    public DateTimeOffset FechaSolicitudUtc { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? FechaUltimaConsultaUtc { get; set; }
}
