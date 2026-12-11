using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Urgencias.Application.CasosUso.Referencias.GestionarReferencias;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.Flujos;

/// <summary>
/// Pruebas de integración para CU30 (Recibir referencia de Consulta Externa)
/// y reglas de CONTRATO-HOSPITAL.md (rol SERVICIO + modulo CE, idempotencia 201/200,
/// fechas en hora local sin zona, formato de errores { errors: [{ code, detail }] }).
/// </summary>
public sealed class ReferenciasExternasIntegrationTests
{
    private static readonly JsonSerializerOptions JsonOpciones = new(JsonSerializerDefaults.Web);

    private sealed class RepositorioReferenciasMemoria : IReferenciaExternaRepositorio
    {
        private readonly List<ReferenciaExterna> _datos = [];

        public Task<ReferenciaExterna?> ObtenerPorOrigenYFolioAsync(string moduloOrigen, string folioReferencia, CancellationToken cancellationToken = default) =>
            Task.FromResult(_datos.FirstOrDefault(r => r.ModuloOrigen == moduloOrigen && r.FolioReferencia == folioReferencia));

        public Task<(ReferenciaExterna Referencia, bool CreadaNueva)> CrearSiNoExisteAsync(ReferenciaExterna referencia, CancellationToken cancellationToken = default)
        {
            var ex = _datos.FirstOrDefault(x => x.ModuloOrigen == referencia.ModuloOrigen && x.FolioReferencia == referencia.FolioReferencia);
            if (ex is not null) return Task.FromResult((ex, false));
            _datos.Add(referencia);
            return Task.FromResult((referencia, true));
        }

        public Task<ReferenciaExterna?> ObtenerPorFolioSolicitudAsync(string folioSolicitud, CancellationToken cancellationToken = default) =>
            Task.FromResult(_datos.FirstOrDefault(r => r.FolioSolicitud == folioSolicitud));

        public Task<ReferenciaExterna?> ObtenerPorFolioSolicitudEscrituraAsync(string folioSolicitud, CancellationToken cancellationToken = default) =>
            ObtenerPorFolioSolicitudAsync(folioSolicitud, cancellationToken);

        public Task ActualizarAsync(ReferenciaExterna referencia, CancellationToken cancellationToken = default)
        {
            var idx = _datos.FindIndex(r => r.Id == referencia.Id);
            if (idx >= 0) _datos[idx] = referencia;
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<ReferenciaExterna>> ListarBandejaAsync(EstadoReferenciaExterna? estado = null, CancellationToken cancellationToken = default)
        {
            var q = estado.HasValue ? _datos.Where(r => r.Estado == estado.Value) : _datos;
            return Task.FromResult<IReadOnlyList<ReferenciaExterna>>(q.ToList());
        }
    }

    private sealed class Cu30WebFactory : WebApplicationFactory<Program>
    {
        private readonly string _signingKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:Issuer"] = "hospital-seguridad",
                    ["Jwt:Audience"] = "hospital-api",
                    ["Jwt:SigningKey"] = _signingKey,
                    ["Jwt:RequireHttpsMetadata"] = "false"
                });
            });

            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IReferenciaExternaRepositorio>();
                services.AddSingleton<IReferenciaExternaRepositorio, RepositorioReferenciasMemoria>();
            });
        }

        public HttpClient CrearCliente(string sub, string rol, string? modulo = null)
        {
            var client = CreateClient();
            var creds = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_signingKey)),
                SecurityAlgorithms.HmacSha256);

            var claims = new List<Claim>
            {
                new(JwtRegisteredClaimNames.Sub, sub),
                new("rol", rol),
                new("personalUuid", Guid.NewGuid().ToString("D"))
            };

            if (!string.IsNullOrWhiteSpace(modulo))
            {
                claims.Add(new Claim("modulo", modulo));
            }

            var token = new JwtSecurityToken(
                issuer: "hospital-seguridad",
                audience: "hospital-api",
                claims: claims,
                notBefore: DateTime.UtcNow.AddMinutes(-2),
                expires: DateTime.UtcNow.AddMinutes(15),
                signingCredentials: creds);

            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(token));

            return client;
        }
    }

    [Fact]
    public async Task CU30_RecibirConsultarIdempotenciaYBandejaRecepcion()
    {
        using var factory = new Cu30WebFactory();
        var ce = factory.CrearCliente("svc-consulta-externa", RolesUrgencias.Servicio, modulo: "CE");
        var recepcion = factory.CrearCliente("rec-01", RolesUrgencias.Recepcionista);

        var payload = new
        {
            moduloOrigen = "CE",
            folioReferencia = "CE-2026-0001",
            pacienteUuid = Guid.NewGuid(),
            motivo = "Crisis hipertensiva refractaria",
            diagnostico = "Hipertensión arterial estadio 2",
            prioridad = "URGENTE",
            personalUuid = Guid.NewGuid()
        };

        // 1. Primera vez -> 201 Created con URG-REF-..., estado SOLICITADA y fecha local SIN 'Z'
        var r1 = await ce.PostAsJsonAsync("/api/externa/v1/referencias", payload);
        Assert.Equal(HttpStatusCode.Created, r1.StatusCode);

        var json1 = await r1.Content.ReadAsStringAsync();
        using var doc1 = JsonDocument.Parse(json1);
        var atributos1 = doc1.RootElement.GetProperty("data").GetProperty("attributes");
        var folioSolicitud = atributos1.GetProperty("folioSolicitud").GetString()!;
        var estado = atributos1.GetProperty("estado").GetString();
        var fechaTexto = atributos1.GetProperty("fechaSolicitud").GetString()!;

        Assert.StartsWith("URG-REF-", folioSolicitud);
        Assert.Equal("SOLICITADA", estado);
        Assert.DoesNotContain("Z", fechaTexto);

        // 2. Reintento con mismo moduloOrigen y folioReferencia -> 200 OK con el mismo folio
        var r2 = await ce.PostAsJsonAsync("/api/externa/v1/referencias", payload);
        Assert.Equal(HttpStatusCode.OK, r2.StatusCode);

        using var doc2 = JsonDocument.Parse(await r2.Content.ReadAsStringAsync());
        Assert.Equal(folioSolicitud, doc2.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("folioSolicitud").GetString());

        // 3. Consulta GET por CE -> 200 OK
        var rGet = await ce.GetAsync($"/api/externa/v1/referencias/{folioSolicitud}");
        Assert.Equal(HttpStatusCode.OK, rGet.StatusCode);
        using var docGet = JsonDocument.Parse(await rGet.Content.ReadAsStringAsync());
        Assert.Equal("SOLICITADA", docGet.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("estado").GetString());

        // 4. Bandeja de Recepción lista la referencia y la marca como RECIBIDA
        var rBandeja = await recepcion.GetAsync("/api/recepcion/referencias?estado=SOLICITADA");
        Assert.Equal(HttpStatusCode.OK, rBandeja.StatusCode);
        var bandeja = await rBandeja.Content.ReadFromJsonAsync<List<DetalleReferenciaExternaDto>>(JsonOpciones);
        Assert.Single(bandeja!);

        var rPatch = await recepcion.PatchAsJsonAsync(
            $"/api/recepcion/referencias/{folioSolicitud}/estado",
            new { nuevoEstado = EstadoReferenciaExterna.RECIBIDA, folioIngresoAsociado = "URG-20261210-11112222", observaciones = "Ingresado en recepción" });
        Assert.Equal(HttpStatusCode.OK, rPatch.StatusCode);

        // 5. CE vuelve a consultar su folio -> ahora ve RECIBIDA
        var rGet2 = await ce.GetAsync($"/api/externa/v1/referencias/{folioSolicitud}");
        using var docGet2 = JsonDocument.Parse(await rGet2.Content.ReadAsStringAsync());
        Assert.Equal("RECIBIDA", docGet2.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("estado").GetString());

        // 6. Folio inexistente -> 404 con formato { errors: [{ code, detail }] }
        var r404 = await ce.GetAsync("/api/externa/v1/referencias/URG-REF-NOEXISTE");
        Assert.Equal(HttpStatusCode.NotFound, r404.StatusCode);
        Assert.Contains("REFERENCIA_NO_ENCONTRADA", await r404.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task CU30_AceptaSobreDataAttributesYDiagnosticoComoObjeto()
    {
        using var factory = new Cu30WebFactory();
        var ce = factory.CrearCliente("svc-consulta-externa", RolesUrgencias.Servicio, modulo: "CE");

        var payload = new
        {
            data = new
            {
                type = "referencia",
                attributes = new
                {
                    moduloOrigen = "CE",
                    folioReferencia = "CE-2026-0099",
                    pacienteUuid = Guid.NewGuid(),
                    motivo = "Dolor torácico opresivo",
                    diagnostico = new { codigoCie10 = "I20.0", descripcion = "Angina inestable" },
                    prioridad = "URGENTE",
                    personalUuid = Guid.NewGuid()
                }
            }
        };

        var respuesta = await ce.PostAsJsonAsync("/api/externa/v1/referencias", payload);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);

        using var doc = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        var data = doc.RootElement.GetProperty("data");
        Assert.Equal("referencia", data.GetProperty("type").GetString());
        var atributos = data.GetProperty("attributes");
        Assert.StartsWith("URG-REF-", atributos.GetProperty("folioSolicitud").GetString());
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}$", atributos.GetProperty("fechaSolicitud").GetString()!);
    }

    [Fact]
    public async Task CU30_CodigoCie10Invalido_SeRechaza()
    {
        using var factory = new Cu30WebFactory();
        var ce = factory.CrearCliente("svc-consulta-externa", RolesUrgencias.Servicio, modulo: "CE");

        var respuesta = await ce.PostAsJsonAsync("/api/externa/v1/referencias", new
        {
            data = new
            {
                attributes = new
                {
                    moduloOrigen = "CE",
                    folioReferencia = "CE-2026-0100",
                    pacienteUuid = Guid.NewGuid(),
                    motivo = "Prueba",
                    diagnostico = new { codigoCie10 = "NO-ES-CIE", descripcion = "x" }
                }
            }
        });

        Assert.False(respuesta.IsSuccessStatusCode);
        Assert.Contains("codigoCie10", await respuesta.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task CU30_SoloModuloCEConRolServicioPuedeCrearReferencias()
    {
        using var factory = new Cu30WebFactory();
        var otroModulo = factory.CrearCliente("svc-alm", RolesUrgencias.Servicio, modulo: "ALM");
        var recepcion = factory.CrearCliente("rec-01", RolesUrgencias.Recepcionista);

        var payload = new
        {
            moduloOrigen = "CE",
            folioReferencia = "CE-2026-9999",
            pacienteUuid = Guid.NewGuid(),
            motivo = "Prueba seguridad"
        };

        var rOtro = await otroModulo.PostAsJsonAsync("/api/externa/v1/referencias", payload);
        var rRec = await recepcion.PostAsJsonAsync("/api/externa/v1/referencias", payload);

        Assert.Equal(HttpStatusCode.Forbidden, rOtro.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, rRec.StatusCode);
    }

    [Fact]
    public void FechaHoraLocal_ConvierteUtcALocalSinZona()
    {
        var utc = new DateTimeOffset(2026, 12, 10, 5, 30, 0, TimeSpan.Zero);
        var local = FechaHoraLocal.ConvertirDeUtcALocalSinZona(utc);

        Assert.Equal(DateTimeKind.Unspecified, local.Kind);
        Assert.Equal(DateTimeKind.Unspecified, FechaHoraLocal.Ahora().Kind);
    }
}
