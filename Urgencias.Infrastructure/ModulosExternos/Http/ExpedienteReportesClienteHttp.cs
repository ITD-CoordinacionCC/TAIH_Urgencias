using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Infrastructure.ModulosExternos.Http;

/// <summary>
/// Cliente HTTP de Expediente Clínico (equipo 9) para documentos, contrato confirmado el 10 dic:
/// - EXP-5 POST /api/documentos-clinicos (type documentoClinico): 201 o 200 (mismo folioReferencia) con folioDocumento.
/// - EXP-8 POST /api/fallecimientos: 201 con folioDocumento; 409 si ya estaba registrado (se toma como éxito).
/// Fechas en hora local de México sin zona. Token, 5 s, reintentos y registro previo vienen de la base.
/// </summary>
public sealed class ExpedienteReportesClienteHttp : ClienteModuloExternoHttpBase, IExpedienteReportesCliente
{
    public const string RutaDocumentos = "/api/documentos-clinicos";
    public const string RutaFallecimientos = "/api/fallecimientos";

    public ExpedienteReportesClienteHttp(
        IHttpClientFactory httpClientFactory,
        IGestorTokenModuloExterno gestorToken,
        ISolicitudExternaRepositorio solicitudRepositorio,
        IOptionsMonitor<OpcionesModulosExternos> opciones,
        ILogger<ExpedienteReportesClienteHttp> logger)
        : base(
            DepartamentoExterno.ExpedienteClinico,
            httpClientFactory,
            gestorToken,
            solicitudRepositorio,
            opciones,
            logger)
    {
    }

    public async Task<AcuseDocumentoExpediente> EnviarDocumentoClinicoAsync(
        DocumentoClinicoExpediente documento,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(documento);

        var (_, sobre) = await EnviarConRegistroPrevioAsync<object, Sobre<AtributosAcuse>>(
            Registro(documento.FolioReferencia, documento.PacienteUuid),
            RutaDocumentos,
            CrearPayloadDocumento(documento),
            r => (r.Data?.Attributes?.FolioDocumento, EstadoSolicitudExternaRegistro.Atendida, r.Data?.Attributes?.Estado),
            cancellationToken);

        var a = sobre?.Data?.Attributes;
        return new AcuseDocumentoExpediente(documento.FolioReferencia, a?.FolioDocumento, a?.Estado ?? "FIRMADO");
    }

    public async Task<AcuseDocumentoExpediente> RegistrarFallecimientoAsync(
        FallecimientoExpediente fallecimiento,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fallecimiento);

        try
        {
            var (_, sobre) = await EnviarConRegistroPrevioAsync<object, Sobre<AtributosAcuse>>(
                Registro(fallecimiento.FolioReferencia, fallecimiento.PacienteUuid),
                RutaFallecimientos,
                CrearPayloadFallecimiento(fallecimiento),
                r => (r.Data?.Attributes?.FolioDocumento, EstadoSolicitudExternaRegistro.Atendida, r.Data?.Attributes?.Estado),
                cancellationToken);

            var a = sobre?.Data?.Attributes;
            return new AcuseDocumentoExpediente(fallecimiento.FolioReferencia, a?.FolioDocumento, a?.Estado ?? "FIRMADO");
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Conflict)
        {
            // 409: la defunción ya estaba registrada (por ejemplo, en un reenvío). No es un error para Urgencias.
            return new AcuseDocumentoExpediente(fallecimiento.FolioReferencia, null, "YA_REGISTRADO");
        }
    }

    public static object CrearPayloadDocumento(DocumentoClinicoExpediente d) => new
    {
        data = new
        {
            type = "documentoClinico",
            attributes = new
            {
                moduloOrigen = RolesUrgencias.CodigoModuloUrgencias,
                folioReferencia = d.FolioReferencia,
                pacienteUuid = d.PacienteUuid.ToString("D"),
                tipoDocumento = d.TipoDocumento,
                // [Suposición]: tipoNota también afuera, además de dentro de contenido, hasta que Expediente confirme dónde lo lee.
                tipoNota = d.TipoNota,
                autorPersonalUuid = d.AutorPersonalUuid?.ToString("D"),
                fechaHora = HoraMexico.Formatear(d.FechaHoraUtc),
                contenido = d.Contenido
            }
        }
    };

    public static object CrearPayloadFallecimiento(FallecimientoExpediente f) => new
    {
        data = new
        {
            type = "fallecimiento",
            attributes = new
            {
                moduloOrigen = RolesUrgencias.CodigoModuloUrgencias,
                folioReferencia = f.FolioReferencia,
                pacienteUuid = f.PacienteUuid.ToString("D"),
                fechaHoraFallecimiento = HoraMexico.Formatear(f.FechaHoraFallecimientoUtc),
                causaCie10 = f.CausaCie10,
                causaDescripcion = f.CausaDescripcion,
                medicoCertificaPersonalUuid = f.MedicoCertificaPersonalUuid?.ToString("D"),
                observaciones = f.Observaciones
            }
        }
    };

    /// <summary>
    /// El registro previo de la base se identifica con un UID; Expediente usa el folioReferencia,
    /// así que el UID se deriva del folio: el mismo documento siempre cae en el mismo registro.
    /// </summary>
    private static SolicitudExternaRegistro Registro(string folioReferencia, Guid pacienteUuid) => new()
    {
        ModuloOrigen = RolesUrgencias.CodigoModuloUrgencias,
        Modulo = DepartamentoExterno.ExpedienteClinico,
        UidOrigen = UidDesdeFolio(folioReferencia),
        PacienteUuid = pacienteUuid,
        FolioIngreso = folioReferencia,
        Estado = EstadoSolicitudExternaRegistro.Pendiente
    };

    public static Guid UidDesdeFolio(string folioReferencia) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"URG|EXP|{folioReferencia}")).AsSpan(0, 16));

    private sealed record Sobre<T>(DatosSobre<T>? Data);

    private sealed record DatosSobre<T>(string? Type, T? Attributes);

    private sealed record AtributosAcuse(string? FolioDocumento, string? Estado);
}
