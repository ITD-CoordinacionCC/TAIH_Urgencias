using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Urgencias.Web.Front;
using Urgencias.Web.Seguridad;
using Xunit;

namespace Urgencias.Tests.Front;

/// <summary>Utilidades del front (Persona C): hora de México en formularios y token de la persona para Almacén.</summary>
public sealed class HoraYTokenFrontTests
{
    // ---- HoraFront ----

    [Fact]
    public void DesdeLocal_InterpretaLaHoraComoDeMexico()
    {
        var resultado = HoraFront.DesdeLocal(new DateTime(2026, 12, 12, 10, 30, 0, DateTimeKind.Local));

        Assert.Equal(TimeSpan.FromHours(-6), resultado.Offset);
        Assert.Equal(new DateTimeOffset(2026, 12, 12, 16, 30, 0, TimeSpan.Zero), resultado.ToUniversalTime());
    }

    [Fact]
    public void AhoraLocal_VieneSinSegundosYSinZona()
    {
        var ahora = HoraFront.AhoraLocal();

        Assert.Equal(0, ahora.Second);
        Assert.Equal(0, ahora.Millisecond);
        Assert.Equal(DateTimeKind.Unspecified, ahora.Kind);
        Assert.InRange(HoraFront.DesdeLocal(ahora), DateTimeOffset.UtcNow.AddMinutes(-2), DateTimeOffset.UtcNow.AddMinutes(1));
    }

    [Fact]
    public void Mostrar_ConvierteUtcAHoraDeMexico()
    {
        Assert.Equal("12/12 12:05", HoraFront.Mostrar(new DateTimeOffset(2026, 12, 12, 18, 5, 0, TimeSpan.Zero)));
    }

    // ---- TokenUsuarioActualHttp ----

    private static TokenUsuarioActualHttp Crear(HttpContext? contexto) =>
        new(new HttpContextAccessor { HttpContext = contexto });

    [Fact]
    public async Task SinPeticion_NoHayToken()
    {
        Assert.Null(await Crear(null).ObtenerAccessTokenAsync());
    }

    [Theory]
    [InlineData("Bearer abc.def.ghi")]
    [InlineData("bearer   abc.def.ghi  ")]
    public async Task EnLaApi_TomaElTokenDelEncabezado(string encabezado)
    {
        var contexto = new DefaultHttpContext();
        contexto.Request.Headers.Authorization = encabezado;

        Assert.Equal("abc.def.ghi", await Crear(contexto).ObtenerAccessTokenAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EnElFront_TomaElTokenGuardadoEnLaCookie(bool hayToken)
    {
        var propiedades = new AuthenticationProperties();
        if (hayToken)
        {
            propiedades.StoreTokens([new AuthenticationToken { Name = "access_token", Value = "token-de-la-cookie" }]);
        }

        var autenticacion = Substitute.For<IAuthenticationService>();
        autenticacion.AuthenticateAsync(Arg.Any<HttpContext>(), FrontSeguridadExtensions.EsquemaFront)
            .Returns(AuthenticateResult.Success(new AuthenticationTicket(
                new ClaimsPrincipal(new ClaimsIdentity("prueba")), propiedades, FrontSeguridadExtensions.EsquemaFront)));

        var contexto = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddSingleton(autenticacion).BuildServiceProvider()
        };
        contexto.Request.Headers.Authorization = "Basic no-es-bearer";

        var token = await Crear(contexto).ObtenerAccessTokenAsync();

        Assert.Equal(hayToken ? "token-de-la-cookie" : null, token);
    }
}
