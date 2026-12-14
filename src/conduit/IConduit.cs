using conduit.Exceptions;
using conduit.Pipes;

namespace conduit;

/// <summary>
/// Represents the main interface for pushing requests through the Conduit system.
/// </summary>
public interface IConduit
{
    /// <summary>
    /// Pushes a request through its Conduit pipe and awaits a response.
    /// </summary>
    /// <typeparam name="TResponse">The type of the response expected from the request.</typeparam>
    /// <param name="request">The request to be processed.</param>
    /// <param name="cancellationToken">A cancellation token to observe while waiting for the task to complete.</param>
    /// <returns>A task that represents the asynchronous operation, returning the response.</returns>
    /// <exception cref="PipeNotFoundException">Thrown when a suitable pipe for the request type cannot be found.</exception>
    Task<TResponse?> PushAsync<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
        where TResponse : class;
    
    /// <summary>
    /// Pushes a request through the Conduit and awaits a response. While timing and recording information about each stage.
    /// </summary>
    /// <typeparam name="TResponse">The type of the response expected from the request.</typeparam>
    /// <param name="request">The request to push.</param>
    /// <param name="cancellationToken">A cancellation token to observe while waiting for the task to complete.</param>
    /// <returns>A task that represents the asynchronous operation, returning the response wrapped in debugging information.</returns>
    /// <exception cref="PipeNotFoundException">Thrown when a suitable pipe for the request type cannot be found.</exception>
    Task<DebugResult<TResponse?>> PushWithDebugAsync<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
        where TResponse : class;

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

    /// <summary>
    /// Publishes a notification to every outlet that accepts it: outlets for its runtime type, then its base classes,
    /// then its interfaces. Having no outlets is not an error (ADR-0027).
    /// </summary>
    /// <typeparam name="TNotification">The compile-time type of the notification. Outlets are found by its runtime type.</typeparam>
    /// <param name="notification">The notification to publish.</param>
    /// <param name="cancellationToken">A cancellation token.</param>
    /// <returns>A task that completes when the outlets have run.</returns>
    Task PublishAsync<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
        where TNotification : INotification;

    /// <summary>
    /// Publishes a notification whose type is only known at runtime, as <see cref="PublishAsync{TNotification}"/> does.
    /// </summary>
    /// <param name="notification">The notification to publish. It must implement <see cref="INotification"/>.</param>
    /// <param name="cancellationToken">A cancellation token.</param>
    /// <returns>
    /// A task that completes when the outlets have run. It faults with <see cref="ArgumentException"/> for an object
    /// that isn't an <see cref="INotification"/>.
    /// </returns>
    Task PublishObjectAsync(object notification, CancellationToken cancellationToken = default);
}
