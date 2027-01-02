using conduit.Exceptions;
using conduit.Pipes;

namespace conduit;

/// <summary>
/// Pushes requests through their pipes and returns the responses: the push half of <see cref="IConduit"/>, for code
/// that only pushes. Conduit's equivalent of MediatR's <c>ISender</c> (ADR-0029).
/// </summary>
public interface IPump
{
    /// <summary>
    /// Pushes a request through its Conduit pipe and awaits a response.
    /// </summary>
    /// <typeparam name="TResponse">The type of the response expected from the request.</typeparam>
    /// <param name="request">The request to be processed.</param>
    /// <param name="cancellationToken">A cancellation token to observe while waiting for the task to complete.</param>
    /// <returns>
    /// A task that represents the asynchronous operation, returning the response; <c>default</c> (null for a class,
    /// <c>default(T)</c> for a struct) if no stage produced one (ADR-0031).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is null.</exception>
    /// <exception cref="PipeNotFoundException">Thrown when a suitable pipe for the request type cannot be found.</exception>
    Task<TResponse?> PushAsync<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default);
    
    /// <summary>
    /// Pushes a request through the Conduit and awaits a response. While timing and recording information about each stage.
    /// </summary>
    /// <typeparam name="TResponse">The type of the response expected from the request.</typeparam>
    /// <param name="request">The request to push.</param>
    /// <param name="cancellationToken">A cancellation token to observe while waiting for the task to complete.</param>
    /// <returns>
    /// A task that represents the asynchronous operation, returning the response wrapped in debugging information;
    /// the response is <c>default</c> if no stage produced one (ADR-0031).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is null.</exception>
    /// <exception cref="PipeNotFoundException">Thrown when a suitable pipe for the request type cannot be found.</exception>
    Task<DebugResult<TResponse?>> PushWithDebugAsync<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Pushes a request whose type is only known at runtime, such as one deserialized from a queue, and awaits
    /// its response. The response type comes from the <see cref="IRequest{TResponse}"/> the request implements.
    /// A separate name rather than a <c>PushAsync</c> overload, so a typed request whose response type can't be
    /// inferred fails to compile instead of falling into this method (ADR-0023).
    /// </summary>
    /// <param name="request">The request to push. Must implement exactly one <see cref="IRequest{TResponse}"/>.</param>
    /// <param name="cancellationToken">A cancellation token to observe while waiting for the task to complete.</param>
    /// <returns>A task that represents the asynchronous operation, returning the response.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="request"/> doesn't implement exactly one <see cref="IRequest{TResponse}"/>.</exception>
    /// <exception cref="PipeNotFoundException">Thrown when a suitable pipe for the request type cannot be found.</exception>
    Task<object?> PushObjectAsync(object request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Pushes a request whose type is only known at runtime and awaits its response, while timing and recording
    /// information about each stage. See <see cref="PushObjectAsync"/>.
    /// </summary>
    /// <param name="request">The request to push. Must implement exactly one <see cref="IRequest{TResponse}"/>.</param>
    /// <param name="cancellationToken">A cancellation token to observe while waiting for the task to complete.</param>
    /// <returns>A task that represents the asynchronous operation, returning the response wrapped in debugging information.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="request"/> doesn't implement exactly one <see cref="IRequest{TResponse}"/>.</exception>
    /// <exception cref="PipeNotFoundException">Thrown when a suitable pipe for the request type cannot be found.</exception>
    Task<DebugResult<object?>> PushObjectWithDebugAsync(object request, CancellationToken cancellationToken = default);
}
