using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Infrastructure.ModulosExternos.Http;

/// <summary>
/// Cliente HTTP real de Almacén (equipo 6) para requisiciones de insumos (CU21/CU23),
/// alineado al contrato real de TAIH_Almacen:
/// - GET  /api/catalogo/insumos?q=...
/// - POST /api/solicitudes-insumos                       (body plano; respuesta URG en data.attributes.folio)
/// - GET  /api/solicitudes-insumos/{folio}/seguimiento   (estado, partidas, comprobantes)
/// - GET  /api/solicitudes-insumos/{folio}/comprobantes/{folioSalida}
/// - POST /api/salidas/{folioSalida}/acuse               (partidas con partidaSalidaId, aceptada, rechazada, motivo)
/// Token: JWT RS256 emitido por Seguridad Informática (/connect/token).
/// </summary>
public sealed class AlmacenClienteHttp : ClienteModuloExternoHttpBase, IAlmacenCliente
{
    public const string AreaSolicitanteIdPorDefecto = "a996c0a7-cef4-4540-a59a-653a49bf41fd";

    private readonly IOptionsMonitor<OpcionesModulosExternos> _opciones;

    public AlmacenClienteHttp(
        IHttpClientFactory httpClientFactory,
        IGestorTokenModuloExterno gestorToken,
        ISolicitudExternaRepositorio solicitudRepositorio,
        IOptionsMonitor<OpcionesModulosExternos> opciones,
        ILogger<AlmacenClienteHttp> logger)
        : base(
            DepartamentoExterno.Almacen,
            httpClientFactory,
            gestorToken,
            solicitudRepositorio,
            opciones,
            logger)
    {
        _opciones = opciones;
    }

    private Guid ObtenerAreaSolicitanteId()
    {
        var valor = _opciones.CurrentValue.Modulos.TryGetValue(nameof(DepartamentoExterno.Almacen), out var cfg)
            ? cfg.AreaSolicitanteId
            : null;

        return Guid.TryParse(valor, out var parsed) && parsed != Guid.Empty
            ? parsed
            : Guid.Parse(AreaSolicitanteIdPorDefecto);
    }

    public DepartamentoExterno Departamento => Modulo;

    public async Task<AcuseSolicitudInsumos> CrearSolicitudAsync(
        SolicitudInsumosAlmacen solicitud,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);

        var registro = new SolicitudExternaRegistro
        {
            ModuloOrigen = RolesUrgencias.CodigoModuloUrgencias,
            Modulo = DepartamentoExterno.Almacen,
            UidOrigen = solicitud.BorradorId,
            Estado = EstadoSolicitudExternaRegistro.Pendiente
        };

        var payload = new
        {
            borradorId = solicitud.BorradorId.ToString("D"),
            areaSolicitanteId = ObtenerAreaSolicitanteId().ToString("D"),
            moduloOrigen = RolesUrgencias.CodigoModuloUrgencias,
            prioridad = CodigosAlmacen.DePrioridad(solicitud.Prioridad),
            partidas = solicitud.Partidas.Select(p => new
            {
                clave = p.Clave,
                cantidad = p.Cantidad
            }).ToArray(),
            requeridaPara = (DateTime?)null
        };

        var (_, respuestaJson) = await EnviarConRegistroPrevioAsync<object, JsonElement>(
            registro,
            "/api/solicitudes-insumos",
            payload,
            json =>
            {
                var folio = ExtraerFolioRequisicion(json);
                return (folio, EstadoSolicitudExternaRegistro.Enviada, CodigosAlmacen.EstadoSolicitada);
            },
            cancellationToken);

        var folioFinal = ExtraerFolioRequisicion(respuestaJson)
            ?? throw new HttpRequestException("Almacén respondió sin folio de requisición.");

        return new AcuseSolicitudInsumos(folioFinal, CodigosAlmacen.EstadoSolicitada);
    }

    public async Task<SeguimientoInsumosDto?> ConsultarSeguimientoAsync(
        string folio,
        CancellationToken cancellationToken = default)
    {
        var json = await ConsultarGetAsync<JsonElement?>(
            $"/api/solicitudes-insumos/{Uri.EscapeDataString(folio)}/seguimiento",
            cancellationToken);

        if (json is null || json.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        var raiz = DesenvolverSiAplica(json.Value);
        var folioReal = LeerTexto(raiz, "folio") ?? folio;
        var estado = LeerTexto(raiz, "estado") ?? CodigosAlmacen.EstadoSolicitada;
        var partidas = LeerPartidasSeguimiento(raiz);
        var comprobantes = LeerComprobantes(raiz);

        return new SeguimientoInsumosDto(
            folioReal,
            estado,
            partidas,
            comprobantes,
            FechaHoraLocal.Ahora());
    }

    public async Task<string> ConfirmarRecepcionAsync(
        string folio,
        AcuseRecepcionInsumos acuse,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(acuse);

        var comprobanteJson = await ConsultarGetAsync<JsonElement?>(
            $"/api/solicitudes-insumos/{Uri.EscapeDataString(folio)}/comprobantes/{Uri.EscapeDataString(acuse.FolioSalida)}",
            cancellationToken);

        if (comprobanteJson is null || comprobanteJson.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            throw new HttpRequestException(
                $"Almacén no encontró el comprobante de salida '{acuse.FolioSalida}'.",
                null,
                HttpStatusCode.NotFound);
        }

        var partidasComprobante = ExtraerPartidasComprobante(DesenvolverSiAplica(comprobanteJson.Value));
        var aceptadasPorClave = acuse.PartidasAceptadas
            .GroupBy(p => p.Clave.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.CantidadAceptada), StringComparer.OrdinalIgnoreCase);

        var partidasPayload = new List<object>();
        foreach (var partida in partidasComprobante)
        {
            var aceptada = aceptadasPorClave.TryGetValue(partida.Clave, out var cant) ? cant : 0;
            var rechazada = Math.Max(0, partida.CantidadSurtida - aceptada);
            partidasPayload.Add(new
            {
                partidaSalidaId = partida.PartidaSalidaId.ToString("D"),
                aceptada,
                rechazada,
                motivo = rechazada > 0 ? (acuse.Observaciones ?? "Diferencia detectada en recepción de Urgencias") : null
            });
        }

        var registro = new SolicitudExternaRegistro
        {
            ModuloOrigen = RolesUrgencias.CodigoModuloUrgencias,
            Modulo = DepartamentoExterno.Almacen,
            UidOrigen = Guid.NewGuid(),
            FolioIngreso = folio,
            FolioExterno = acuse.FolioSalida,
            Estado = EstadoSolicitudExternaRegistro.Pendiente
        };

        var payload = new { partidas = partidasPayload };

        await EnviarConRegistroPrevioAsync<object, JsonElement>(
            registro,
            $"/api/salidas/{Uri.EscapeDataString(acuse.FolioSalida)}/acuse",
            payload,
            _ => (acuse.FolioSalida, EstadoSolicitudExternaRegistro.Atendida, CodigosAlmacen.EstadoRecibida),
            cancellationToken);

        return CodigosAlmacen.EstadoRecibida;
    }

    public async Task<IReadOnlyList<InsumoCatalogoDto>> ObtenerCatalogoAsync(
        CancellationToken cancellationToken = default)
    {
        var resultados = await ConsultarGetAsync<List<ItemCatalogoAlmacen>>(
            "/api/catalogo/insumos?q=IN",
            cancellationToken);

        if (resultados is null || resultados.Count == 0)
        {
            resultados = await ConsultarGetAsync<List<ItemCatalogoAlmacen>>(
                "/api/catalogo/insumos?q=de",
                cancellationToken);
        }

        if (resultados is null)
        {
            return [];
        }

        return resultados
            .Where(i => !string.IsNullOrWhiteSpace(i.Clave))
            .Select(i => new InsumoCatalogoDto(
                i.Clave!.Trim(),
                i.Nombre?.Trim() ?? i.Clave.Trim(),
                i.UnidadBase?.Trim() ?? "pieza"))
            .ToList();
    }

    public async Task<EstadoSolicitudExterna?> ConsultarEstadoAsync(
        string folioExterno,
        CancellationToken cancellationToken = default)
    {
        var seguimiento = await ConsultarSeguimientoAsync(folioExterno, cancellationToken);
        if (seguimiento is null)
        {
            return null;
        }

        return new EstadoSolicitudExterna(
            seguimiento.Folio,
            CodigosAlmacen.AEstadoGenerico(seguimiento.Estado),
            null,
            DateTimeOffset.UtcNow);
    }

    public static string? ExtraerFolioRequisicion(JsonElement json)
    {
        var nodo = DesenvolverSiAplica(json);
        return LeerTexto(nodo, "folio");
    }

    private static JsonElement DesenvolverSiAplica(JsonElement raiz)
    {
        if (raiz.ValueKind == JsonValueKind.Object &&
            IntentarPropiedad(raiz, "data", out var data) &&
            data.ValueKind == JsonValueKind.Object)
        {
            if (IntentarPropiedad(data, "attributes", out var attrs) && attrs.ValueKind == JsonValueKind.Object)
            {
                return attrs;
            }

            return data;
        }

        return raiz;
    }

    private static IReadOnlyList<SeguimientoPartidaDto>? LeerPartidasSeguimiento(JsonElement raiz)
    {
        if (!IntentarPropiedad(raiz, "partidas", out var arr) || arr.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var lista = new List<SeguimientoPartidaDto>();
        foreach (var item in arr.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var clave = LeerTexto(item, "clave");
            if (string.IsNullOrWhiteSpace(clave))
            {
                continue;
            }

            lista.Add(new SeguimientoPartidaDto(
                clave,
                LeerEntero(item, "solicitada"),
                LeerEntero(item, "aprobada"),
                LeerEntero(item, "despachada"),
                LeerEntero(item, "entregada"),
                LeerEntero(item, "cancelada"),
                LeerEntero(item, "pendiente")));
        }

        return lista;
    }

    private static IReadOnlyList<string> LeerComprobantes(JsonElement raiz)
    {
        if (!IntentarPropiedad(raiz, "comprobantes", out var arr) || arr.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var folios = new List<string>();
        foreach (var item in arr.EnumerateArray())
        {
            var folio = item.ValueKind switch
            {
                JsonValueKind.String => item.GetString(),
                JsonValueKind.Object => LeerTexto(item, "folio"),
                _ => null
            };

            if (!string.IsNullOrWhiteSpace(folio))
            {
                folios.Add(folio);
            }
        }

        return folios;
    }

    private static List<PartidaComprobante> ExtraerPartidasComprobante(JsonElement comprobante)
    {
        var lista = new List<PartidaComprobante>();
        if (!IntentarPropiedad(comprobante, "partidas", out var arr) || arr.ValueKind != JsonValueKind.Array)
        {
            return lista;
        }

        foreach (var item in arr.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var idTexto = LeerTexto(item, "partidaSalidaId");
            var clave = LeerTexto(item, "clave");
            if (!Guid.TryParse(idTexto, out var id) || string.IsNullOrWhiteSpace(clave))
            {
                continue;
            }

            lista.Add(new PartidaComprobante(id, clave, LeerEntero(item, "cantidadSurtida")));
        }

        return lista;
    }

    private static bool IntentarPropiedad(JsonElement obj, string nombre, out JsonElement valor)
    {
        if (obj.ValueKind == JsonValueKind.Object)
        {
            var match = obj.EnumerateObject()
                .FirstOrDefault(p => string.Equals(p.Name, nombre, StringComparison.OrdinalIgnoreCase));

            if (match.Value.ValueKind != JsonValueKind.Undefined)
            {
                valor = match.Value;
                return true;
            }
        }

        valor = default;
        return false;
    }

    private static string? LeerTexto(JsonElement obj, string nombre) =>
        IntentarPropiedad(obj, nombre, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;

    private static int LeerEntero(JsonElement obj, string nombre)
    {
        if (!IntentarPropiedad(obj, nombre, out var v) || v.ValueKind != JsonValueKind.Number)
        {
            return 0;
        }

        if (v.TryGetInt32(out var entero))
        {
            return entero;
        }

        return v.TryGetDecimal(out var dec) ? (int)Math.Round(dec, MidpointRounding.AwayFromZero) : 0;
    }

    private sealed record ItemCatalogoAlmacen(string? Clave, string? Nombre, string? UnidadBase);

    private sealed record PartidaComprobante(Guid PartidaSalidaId, string Clave, int CantidadSurtida);
}
