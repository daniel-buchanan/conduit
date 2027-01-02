namespace conduit.Pipes;

/// <summary>
/// The rest of the handler step below a <see cref="IValve{TRequest,TResponse}"/>: the next valve inward, or the
/// handler itself. Calling it lets the request flow on; not calling it closes the valve and skips the handler.
/// </summary>
/// <typeparam name="TResponse">The type of the response.</typeparam>
/// <param name="cancellationToken">
/// The token for everything downstream. Pass <c>default</c> to keep the push's token.
/// </param>
/// <returns>
/// The response produced downstream, or <see cref="Optional{T}.None"/> if there is none, as for a handler stage with an indeterminate result.
/// Each call runs everything downstream again, including the handler.
/// </returns>
public delegate Task<Optional<TResponse>> Downstream<TResponse>(CancellationToken cancellationToken = default);

/// <summary>
/// Wraps a pipe's handler, onion-style: code before and after the handler, reading or replacing its response,
/// skipping it without throwing, or swapping the cancellation token for what runs downstream. The pipe's stages stay
/// a flat sequence; valves wrap only the handler stage (ADR-0026).
/// </summary>
/// <typeparam name="TRequest">The type of the request.</typeparam>
/// <typeparam name="TResponse">The type of the response.</typeparam>
public interface IValve<TRequest, TResponse>
    where TRequest : class, IRequest<TResponse>
{
    /// <summary>
    /// Runs the valve around everything downstream of it.
    /// </summary>
    /// <param name="request">The request being pushed.</param>
    /// <param name="downstream">The rest of the handler step: the next valve inward, or the handler.</param>
    /// <param name="cancellationToken">The token this valve was given.</param>
    /// <returns>
    /// The response for the handler step, or <see cref="Optional{T}.None"/> for none: like a handler's indeterminate result, it doesn't
    /// replace a response an earlier stage produced (ADR-0005).
    /// </returns>
    Task<Optional<TResponse>> ExecuteAsync(TRequest request, Downstream<TResponse> downstream, CancellationToken cancellationToken);
}
