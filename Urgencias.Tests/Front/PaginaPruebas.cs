using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using NSubstitute;
using Urgencias.Application.Comun;

namespace Urgencias.Tests.Front;

/// <summary>
/// Utilidades para probar los PageModels del front sin levantar el servidor:
/// se sustituye ISender (MediatR) y se arma un HttpContext con el rol de la sesión.
/// </summary>
internal static class PaginaPruebas
{
    public const string Folio = "URG-20261212-00000001";
    public static readonly Guid PersonalUuid = Guid.Parse("6f1d2c3b-0a4e-4b5f-8c6d-7e8f9a0b1c23");

    public static T Preparar<T>(T pagina, string? rol = null) where T : PageModel
    {
        var http = new DefaultHttpContext();
        if (rol is not null)
        {
            http.User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim("sub", "usuario-prueba"), new Claim("rol", rol), new Claim("personalUuid", PersonalUuid.ToString())],
                "prueba", "sub", "rol"));
        }

        var modelState = new ModelStateDictionary();
        var actionContext = new ActionContext(http, new RouteData(), new ActionDescriptor(), modelState);
        pagina.PageContext = new PageContext(actionContext)
        {
            ViewData = new ViewDataDictionary(new EmptyModelMetadataProvider(), modelState)
        };
        return pagina;
    }

    public static ISender Responde<T>(this ISender sender, Resultado<T> resultado)
    {
        sender.Send(Arg.Any<IRequest<Resultado<T>>>(), Arg.Any<CancellationToken>()).Returns(resultado);
        return sender;
    }

    public static ISender Lanza<T>(this ISender sender, Exception excepcion)
    {
        sender.Send(Arg.Any<IRequest<Resultado<T>>>(), Arg.Any<CancellationToken>()).Returns(Task.FromException<Resultado<T>>(excepcion));
        return sender;
    }

    /// <summary>Comprueba que nunca se envió un Command/Query que devuelve Resultado&lt;T&gt;.</summary>
    public static Task NoSeEnvio<T>(ISender sender) =>
        sender.DidNotReceive().Send(Arg.Any<IRequest<Resultado<T>>>(), Arg.Any<CancellationToken>());

    /// <summary>Comprueba que se envió una vez el Command/Query <typeparamref name="TSolicitud"/> que cumple la condición.</summary>
    public static Task SeEnvioUnaVez<TSolicitud, T>(ISender sender, Func<TSolicitud, bool> condicion)
        where TSolicitud : IRequest<Resultado<T>> =>
        sender.Received(1).Send(
            Arg.Is<IRequest<Resultado<T>>>(s => Cumple(s, condicion)),
            Arg.Any<CancellationToken>());

    // Arg.Is recibe un árbol de expresión, que no admite 'is'; por eso la comprobación va en un método aparte.
    private static bool Cumple<TSolicitud>(object solicitud, Func<TSolicitud, bool> condicion) =>
        solicitud is TSolicitud tipada && condicion(tipada);

    public static Resultado<T> Fallo<T>(string codigo = "ERROR") => Resultado<T>.Fallo(codigo, "Mensaje de prueba.");

    public static string Errores(PageModel pagina) =>
        string.Join(" | ", pagina.ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
}
