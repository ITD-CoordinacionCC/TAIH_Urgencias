using MediatR;

namespace Urgencias.Application.Comun;

/// <summary>
/// Marca un caso de uso de escritura (CQRS Command).
/// Las escrituras deben ejecutarse contra el nodo primario de MongoDB.
/// </summary>
public interface ICommand<out TResponse> : IRequest<TResponse>
{
}

/// <summary>
/// Marca un caso de uso de lectura (CQRS Query).
/// Las lecturas deben ejecutarse preferentemente contra nodos secundarios (SecondaryPreferred).
/// </summary>
public interface IQuery<out TResponse> : IRequest<TResponse>
{
}
