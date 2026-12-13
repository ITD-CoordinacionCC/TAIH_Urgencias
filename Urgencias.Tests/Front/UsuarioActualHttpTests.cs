using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using Urgencias.Domain.Constantes;
using Urgencias.Web.Seguridad;
using Xunit;

namespace Urgencias.Tests.Front;

/// <summary>Cobertura completa de ramas de UsuarioActualHttp (contexto nulo, claims alternos y fallbacks).</summary>
public sealed class UsuarioActualHttpTests
{
    private static UsuarioActualHttp Crear(HttpContext? contexto)
    {
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(contexto);
        return new UsuarioActualHttp(accessor);
    }

    [Fact]
    public void SinHttpContext_DevuelveValoresVaciosYNoAutenticado()
    {
        var actual = Crear(null);

        Assert.False(actual.EstaAutenticado);
        Assert.Equal(string.Empty, actual.UsuarioId);
        Assert.Null(actual.PersonalUuid);
        Assert.Equal(string.Empty, actual.Nombre);
        Assert.Null(actual.Rol);
        Assert.Null(actual.Modulo);
        Assert.False(actual.TieneRol(RolesUrgencias.Medico));
    }

    [Fact]
    public void ConUsuarioNoAutenticadoSinClaims_DevuelveFallbacks()
    {
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity()) };
        var actual = Crear(http);

        Assert.False(actual.EstaAutenticado);
        Assert.Equal(string.Empty, actual.UsuarioId);
        Assert.Null(actual.PersonalUuid);
        Assert.Equal(string.Empty, actual.Nombre);
        Assert.Null(actual.Rol);
        Assert.Null(actual.Modulo);
        Assert.False(actual.TieneRol(RolesUrgencias.Enfermeria));
    }

    [Fact]
    public void ConClaimsPrincipales_ExtraeIdentidadCompleta()
    {
        var personalUuid = Guid.NewGuid();
        var identity = new ClaimsIdentity(
            [
                new Claim("sub", "usr-001"),
                new Claim("personalUuid", personalUuid.ToString("D")),
                new Claim("nombre", "Dra. Sofía"),
                new Claim("rol", RolesUrgencias.Medico),
                new Claim("modulo", "URG")
            ],
            "jwt");

        var actual = Crear(new DefaultHttpContext { User = new ClaimsPrincipal(identity) });

        Assert.True(actual.EstaAutenticado);
        Assert.Equal("usr-001", actual.UsuarioId);
        Assert.Equal(personalUuid, actual.PersonalUuid);
        Assert.Equal("Dra. Sofía", actual.Nombre);
        Assert.Equal(RolesUrgencias.Medico, actual.Rol);
        Assert.Equal("URG", actual.Modulo);
        Assert.True(actual.TieneRol(RolesUrgencias.Medico));
        Assert.False(actual.TieneRol(RolesUrgencias.Recepcionista));
    }

    [Fact]
    public void ConClaimsAlternosYPersonalUuidInvalido_UsaFallbacks()
    {
        var identityName = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, "id-alterno"),
                new Claim("personalUuid", "no-es-guid"),
                new Claim("name", "Nombre Alterno")
            ],
            "jwt");

        var actualName = Crear(new DefaultHttpContext { User = new ClaimsPrincipal(identityName) });
        Assert.Equal("id-alterno", actualName.UsuarioId);
        Assert.Null(actualName.PersonalUuid);
        Assert.Equal("Nombre Alterno", actualName.Nombre);

        var identityClaimName = new ClaimsIdentity([new Claim(ClaimTypes.Name, "Nombre ClaimTypes")], "jwt");
        var actualClaimName = Crear(new DefaultHttpContext { User = new ClaimsPrincipal(identityClaimName) });
        Assert.Equal("Nombre ClaimTypes", actualClaimName.Nombre);
    }
}
