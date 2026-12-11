using System.Globalization;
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
/// Cliente HTTP real de Expediente Clínico (equipo 9), alineado al contrato real de TAIH_ExpedienteClinico:
/// - EXP-2 GET  /api/pacientes/{pacienteUuid} (ficha de identidad en data.attributes)
/// - EXP-4 GET  /api/pacientes/{pacienteUuid}/resumen-clinico (alergias, crónicos, sangre, edad en data.attributes)
/// - EXP-3 POST /api/pacientes (alta de expediente no identificado con identificado = false en data.attributes)
/// Nota: Expediente no expone fusión de dos expedientes para tokens SERVICIO; la vinculación se conserva en Urgencias.
/// </summary>
public sealed class ExpedienteClinicoClienteHttp : ClienteModuloExternoHttpBase, IExpedienteClinicoCliente
{
    private readonly ILogger<ExpedienteClinicoClienteHttp> _logger;

    public ExpedienteClinicoClienteHttp(
        IHttpClientFactory httpClientFactory,
        IGestorTokenModuloExterno gestorToken,
        ISolicitudExternaRepositorio solicitudRepositorio,
        IOptionsMonitor<OpcionesModulosExternos> opciones,
        ILogger<ExpedienteClinicoClienteHttp> logger)
        : base(
            DepartamentoExterno.ExpedienteClinico,
            httpClientFactory,
            gestorToken,
            solicitudRepositorio,
            opciones,
            logger)
    {
        _logger = logger;
    }

    public async Task<ExpedientePacienteDto?> BuscarPacientePorUuidAsync(
        Guid pacienteUuid,
        CancellationToken cancellationToken = default)
    {
        var sobreFicha = await ConsultarGetAsync<Sobre<AtributosFichaPaciente>>(
            $"/api/pacientes/{pacienteUuid:D}",
            cancellationToken);

        var ficha = sobreFicha?.Data?.Attributes;
        if (ficha is null)
        {
            return null;
        }

        var sobreResumen = await ConsultarGetAsync<Sobre<AtributosResumenClinico>>(
            $"/api/pacientes/{pacienteUuid:D}/resumen-clinico",
            cancellationToken);

        var resumen = sobreResumen?.Data?.Attributes;

        var nombreCompleto = ConstruirNombreCompleto(ficha);
        var fechaNacimiento = ParsearFechaNacimiento(ficha.FechaNacimiento ?? resumen?.FechaNacimiento);
        var alergias = FormatearAlergias(resumen?.Alergias);
        var cronicos = FormatearCronicos(resumen?.PadecimientosCronicos);

        var esProvisional = resumen?.EdadAproximada == true ||
            (string.IsNullOrWhiteSpace(ficha.Curp) &&
             string.Equals(ficha.Nombre?.Trim(), "NO IDENTIFICADO", StringComparison.OrdinalIgnoreCase));

        return new ExpedientePacienteDto(
            ficha.PacienteUuid != Guid.Empty ? ficha.PacienteUuid : pacienteUuid,
            nombreCompleto,
            fechaNacimiento,
            resumen?.EdadAnios,
            ficha.Sexo ?? resumen?.Sexo,
            EstaEmbarazada: null,
            ParsearGrupoSanguineo(resumen?.GrupoSanguineo),
            ParsearFactorRh(resumen?.Rh),
            alergias,
            cronicos,
            esProvisional);
    }

    public async Task<IReadOnlyList<string>> ObtenerAlergiasAsync(
        Guid pacienteUuid,
        CancellationToken cancellationToken = default)
    {
        var sobreResumen = await ConsultarGetAsync<Sobre<AtributosResumenClinico>>(
            $"/api/pacientes/{pacienteUuid:D}/resumen-clinico",
            cancellationToken);

        return FormatearAlergias(sobreResumen?.Data?.Attributes?.Alergias);
    }

    public async Task<Guid> RegistrarPacienteProvisionalAsync(
        SolicitudPacienteProvisional solicitud,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);

        var uidOrigen = Guid.NewGuid();
        var folioReferencia = NormalizarFolioReferencia(solicitud.FolioProvisional, uidOrigen);

        var registro = new SolicitudExternaRegistro
        {
            ModuloOrigen = RolesUrgencias.CodigoModuloUrgencias,
            Modulo = DepartamentoExterno.ExpedienteClinico,
            UidOrigen = uidOrigen,
            FolioIngreso = folioReferencia,
            Estado = EstadoSolicitudExternaRegistro.Pendiente
        };

        var payload = new
        {
            data = new
            {
                type = "paciente",
                attributes = new
                {
                    moduloOrigen = RolesUrgencias.CodigoModuloUrgencias,
                    folioReferencia,
                    identificado = false,
                    sexo = NormalizarSexo(solicitud.SexoAparente),
                    edadAproximadaAnios = solicitud.EdadEstimadaAnios,
                    descripcion = solicitud.DescripcionFisica
                }
            }
        };

        var (_, sobre) = await EnviarConRegistroPrevioAsync<object, Sobre<AtributosPacienteCreado>>(
            registro,
            "/api/pacientes",
            payload,
            r => (r.Data?.Attributes?.PacienteUuid.ToString("D"),
                  EstadoSolicitudExternaRegistro.Enviada,
                  r.Data?.Attributes?.EstadoExpediente ?? "ACTIVO"),
            cancellationToken);

        var pacienteUuid = sobre?.Data?.Attributes?.PacienteUuid
            ?? throw new HttpRequestException("Expediente Clínico respondió sin pacienteUuid.");

        return pacienteUuid;
    }

    public Task<bool> VincularPacienteProvisionalAsync(
        Guid pacienteUuidProvisional,
        Guid pacienteUuidReal,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // Expediente Clínico no expone fusión de dos expedientes para tokens SERVICIO
        // (PUT /api/pacientes/{uuid}/identidad rechaza SERVICIO con 403). La vinculación se registra en Urgencias.
        _logger.LogInformation(
            "Vinculación de expediente provisional {Provisional} -> real {Real} registrada localmente en Urgencias (Expediente no expone fusión para SERVICIO).",
            pacienteUuidProvisional,
            pacienteUuidReal);

        return Task.FromResult(true);
    }

    public static string? NormalizarSexo(string? sexo)
    {
        if (string.IsNullOrWhiteSpace(sexo))
        {
            return null;
        }

        return sexo.Trim().ToUpperInvariant() switch
        {
            "F" or "FEMENINO" or "MUJER" => "F",
            "M" or "MASCULINO" or "HOMBRE" => "M",
            _ => null
        };
    }

    private static string NormalizarFolioReferencia(string? folioProvisional, Guid fallbackUid)
    {
        var limpio = string.IsNullOrWhiteSpace(folioProvisional)
            ? $"URG-PROV-{fallbackUid:N}"[..24]
            : folioProvisional.Trim();

        if (!limpio.StartsWith("URG-", StringComparison.OrdinalIgnoreCase))
        {
            limpio = $"URG-{limpio}";
        }

        return limpio.Length <= 30 ? limpio : limpio[..30];
    }

    private static string ConstruirNombreCompleto(AtributosFichaPaciente ficha)
    {
        var partes = new[] { ficha.Nombre, ficha.ApellidoPaterno, ficha.ApellidoMaterno }
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s!.Trim());

        var unido = string.Join(" ", partes);
        return string.IsNullOrWhiteSpace(unido) ? "NO IDENTIFICADO" : unido;
    }

    private static DateOnly? ParsearFechaNacimiento(string? texto) =>
        !string.IsNullOrWhiteSpace(texto) &&
        DateOnly.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha)
            ? fecha
            : null;

    private static GrupoSanguineo? ParsearGrupoSanguineo(string? grupo) => grupo?.Trim().ToUpperInvariant() switch
    {
        "A" => GrupoSanguineo.A,
        "B" => GrupoSanguineo.B,
        "AB" => GrupoSanguineo.AB,
        "O" => GrupoSanguineo.O,
        _ => null
    };

    private static FactorRh? ParsearFactorRh(string? rh) => rh?.Trim().ToUpperInvariant() switch
    {
        "POSITIVO" or "+" => FactorRh.Positivo,
        "NEGATIVO" or "-" => FactorRh.Negativo,
        _ => null
    };

    private static IReadOnlyList<string> FormatearAlergias(IReadOnlyList<AtributoAlergia>? alergias)
    {
        if (alergias is null || alergias.Count == 0)
        {
            return [];
        }

        return alergias
            .Where(a => !string.IsNullOrWhiteSpace(a.Sustancia))
            .Select(a => string.IsNullOrWhiteSpace(a.Gravedad)
                ? a.Sustancia!.Trim()
                : $"{a.Sustancia!.Trim()} ({a.Gravedad.Trim()})")
            .ToList();
    }

    private static IReadOnlyList<string> FormatearCronicos(IReadOnlyList<AtributoPadecimiento>? cronicos)
    {
        if (cronicos is null || cronicos.Count == 0)
        {
            return [];
        }

        return cronicos
            .Select(c => string.Join(" ", new[] { c.CodigoCie10?.Trim(), c.Descripcion?.Trim() }.Where(s => !string.IsNullOrWhiteSpace(s))))
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .ToList();
    }

    private sealed record Sobre<T>(DatosSobre<T>? Data);

    private sealed record DatosSobre<T>(string? Type, T? Attributes);

    private sealed record AtributosFichaPaciente(
        Guid PacienteUuid,
        string? NumeroExpediente,
        string? Nombre,
        string? ApellidoPaterno,
        string? ApellidoMaterno,
        string? Curp,
        string? FechaNacimiento,
        string? Sexo,
        string? EstadoExpediente,
        bool? Fallecido);

    private sealed record AtributosResumenClinico(
        Guid PacienteUuid,
        string? FechaNacimiento,
        int? EdadAnios,
        bool? EdadAproximada,
        string? Sexo,
        string? GrupoSanguineo,
        string? Rh,
        List<AtributoAlergia>? Alergias,
        List<AtributoPadecimiento>? PadecimientosCronicos);

    private sealed record AtributoAlergia(string? Sustancia, string? Reaccion, string? Gravedad);

    private sealed record AtributoPadecimiento(string? CodigoCie10, string? Descripcion);

    private sealed record AtributosPacienteCreado(
        Guid PacienteUuid,
        string? NumeroExpediente,
        string? EstadoExpediente,
        bool? IdentidadProvisional);
}
