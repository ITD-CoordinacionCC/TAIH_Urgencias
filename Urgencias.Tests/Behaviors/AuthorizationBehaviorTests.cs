using MediatR;
using NSubstitute;
using Urgencias.Application.Comun.Behaviors;
using Urgencias.Application.Comun.Excepciones;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;
using Xunit;

namespace Urgencias.Tests.Behaviors;

public sealed class AuthorizationBehaviorTests
{
    [AutorizarRoles(RolesUrgencias.Recepcionista)]
    private sealed record RequestSoloRecepcionista : IRequest<string>;

    private sealed record RequestSinAtributoDeRoles : IRequest<string>;

    [Fact]
    public async Task Handle_SinAutenticacion_LanzaNoAutenticadoException()
    {
        var usuario = Substitute.For<IUsuarioActual>();
        usuario.EstaAutenticado.Returns(false);

        var behavior = new AuthorizationBehavior<RequestSoloRecepcionista, string>(usuario);

        await Assert.ThrowsAsync<NoAutenticadoException>(() =>
            behavior.Handle(new RequestSoloRecepcionista(), () => Task.FromResult("ok"), CancellationToken.None));
    }

    [Fact]
    public async Task Handle_RequestSinAtributoAutorizarRoles_LanzaAccesoDenegado_DenyByDefault()
    {
        var usuario = CrearUsuarioAutenticado(RolesUrgencias.Recepcionista);
        var behavior = new AuthorizationBehavior<RequestSinAtributoDeRoles, string>(usuario);

        await Assert.ThrowsAsync<AccesoDenegadoException>(() =>
            behavior.Handle(new RequestSinAtributoDeRoles(), () => Task.FromResult("ok"), CancellationToken.None));
    }

    [Fact]
    public async Task Handle_RolAdministrador_EsRechazadoConAccesoDenegado()
    {
        var usuario = CrearUsuarioAutenticado("Administrador");
        var behavior = new AuthorizationBehavior<RequestSoloRecepcionista, string>(usuario);

        await Assert.ThrowsAsync<AccesoDenegadoException>(() =>
            behavior.Handle(new RequestSoloRecepcionista(), () => Task.FromResult("ok"), CancellationToken.None));
    }

    [Fact]
    public async Task Handle_RolValidoPeroNoPermitidoEnEsteCaso_LanzaAccesoDenegado()
    {
        var usuario = CrearUsuarioAutenticado(RolesUrgencias.Medico);
        var behavior = new AuthorizationBehavior<RequestSoloRecepcionista, string>(usuario);

        await Assert.ThrowsAsync<AccesoDenegadoException>(() =>
            behavior.Handle(new RequestSoloRecepcionista(), () => Task.FromResult("ok"), CancellationToken.None));
    }

    [Fact]
    public async Task Handle_RolPermitido_EjecutaSiguientePasoDelPipeline()
    {
        var usuario = CrearUsuarioAutenticado(RolesUrgencias.Recepcionista);
        var behavior = new AuthorizationBehavior<RequestSoloRecepcionista, string>(usuario);

        var resultado = await behavior.Handle(
            new RequestSoloRecepcionista(),
            () => Task.FromResult("permitido"),
            CancellationToken.None);

        Assert.Equal("permitido", resultado);
    }

    private static IUsuarioActual CrearUsuarioAutenticado(string rol)
    {
        var usuario = Substitute.For<IUsuarioActual>();
        usuario.EstaAutenticado.Returns(true);
        usuario.UsuarioId.Returns("usr-01");
        usuario.Rol.Returns(rol);
        usuario.TieneRol(Arg.Any<string>())
            .Returns(call => string.Equals(call.Arg<string>(), rol, StringComparison.OrdinalIgnoreCase));
        return usuario;
    }
}
