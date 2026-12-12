using System.Net;
using Urgencias.Domain.Constantes;
using Xunit;

namespace Urgencias.Tests.Front;

/// <summary>Cuarta tanda (Persona C): casos del Login que faltaban (avisos, sesión activa, regreso y salida).</summary>
public sealed partial class VistasFrontRenderTests
{
    [Fact]
    public async Task Login_SsoFallo_MuestraAviso()
    {
        var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var html = await Html(client, "/Login?error=sso_fallo");

        Assert.Contains("No se pudo completar el inicio de sesión con Seguridad", html);
    }

    [Fact]
    public async Task Login_ConSesionActiva_MuestraQuienEsta()
    {
        var html = await Html(await ClienteConSesion(RolesUrgencias.Enfermeria), "/Login");

        Assert.Contains("Ya tienes sesión como <strong>Enfermería (prueba) (Enfermería)</strong>", html);
    }

    [Fact]
    public async Task Login_RolDePruebaInvalido_NoEntra()
    {
        var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var html = await Enviar(client, "/Login", "/Login?handler=Desarrollo",
            new Dictionary<string, string> { ["rol"] = "URG_ADMIN" });

        Assert.Contains("Rol de prueba no válido.", html);
    }

    [Fact]
    public async Task Login_ReturnUrlLocal_RegresaAEsaPantalla()
    {
        var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var campos = new Dictionary<string, string>
        {
            ["rol"] = RolesUrgencias.Medico,
            ["ReturnUrl"] = "/Atencion/Historial?folio=URG-1",
            ["__RequestVerificationToken"] = await TokenDe(client, "/Login")
        };

        var respuesta = await client.PostAsync("/Login?handler=Desarrollo", new FormUrlEncodedContent(campos));

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        Assert.Equal("/Atencion/Historial?folio=URG-1", respuesta.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Login_SsoApagado_ElBotonNoExiste()
    {
        var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var campos = new Dictionary<string, string> { ["__RequestVerificationToken"] = await TokenDe(client, "/Login") };

        var respuesta = await client.PostAsync("/Login?handler=Sso", new FormUrlEncodedContent(campos));

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }

    [Fact]
    public async Task Salir_CierraLaSesionYRegresaAlLogin()
    {
        var client = await ClienteConSesion(RolesUrgencias.Medico);
        var campos = new Dictionary<string, string> { ["__RequestVerificationToken"] = await TokenDe(client, "/Egreso/Egresar") };

        var respuesta = await client.PostAsync("/Login?handler=Salir", new FormUrlEncodedContent(campos));

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        Assert.Equal("/Login", respuesta.Headers.Location!.OriginalString);
        var despues = await client.GetAsync("/Egreso/Egresar");
        Assert.Equal(HttpStatusCode.Redirect, despues.StatusCode);
    }
}
