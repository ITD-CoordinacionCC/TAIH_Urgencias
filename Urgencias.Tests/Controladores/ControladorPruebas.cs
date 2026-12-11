using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using NSubstitute;
using Urgencias.Application.Comun;
using Urgencias.Web.Comun;
using Xunit;

namespace Urgencias.Tests.Controladores;

/// <summary>
/// Utilidades para probar los controladores de la API sin levantar el servidor:
/// se sustituye ISender (MediatR) y se revisa el código HTTP y el contrato de error que devuelve cada acción.
/// </summary>
internal static class ControladorPruebas
{
    public const string Folio = "URG-20261211-00000001";
    public const string Detalle = "Detalle del error de negocio.";

    public static ISender SenderQueResponde<T>(Resultado<T> resultado)
    {
        var sender = Substitute.For<ISender>();
        sender.Send(Arg.Any<IRequest<Resultado<T>>>(), Arg.Any<CancellationToken>()).Returns(resultado);
        return sender;
    }

    public static Resultado<T> Fallo<T>(string codigo) => Resultado<T>.Fallo(codigo, Detalle);

    /// <summary>Fallo sin código ni mensaje: el controlador debe usar su error genérico.</summary>
    public static Resultado<T> FalloSinDetalle<T>() => new() { Exito = false };

    /// <summary>Éxito sin valor: para acciones que solo reenvían el resultado.</summary>
    public static Resultado<T> ExitoSinValor<T>() => new() { Exito = true };

    public static int? CodigoHttp(IActionResult respuesta) =>
        Assert.IsAssignableFrom<IStatusCodeActionResult>(respuesta).StatusCode;

    public static ErrorContratoItem ErrorUnico(IActionResult respuesta)
    {
        var objeto = Assert.IsAssignableFrom<ObjectResult>(respuesta);
        var contrato = Assert.IsType<RespuestaErrorContrato>(objeto.Value);
        return Assert.Single(contrato.Errors);
    }
}
