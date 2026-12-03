using conduit.logging;

namespace conduit.Pipes.Stages;

/// <summary>
/// Provides an abstract base class for a pipe stage that reads the response produced so far, such as a
/// post-execution stage that audits, caches or publishes based on the handler's response.
/// </summary>
/// <typeparam name="TRequest">The type of the request processed by this stage.</typeparam>
/// <typeparam name="TResponse">The type of the response produced by this stage.</typeparam>
/// <param name="logger">The logger instance to be used by the stage.</param>
public abstract class ResponseAwarePipeStage<TRequest, TResponse>(ILog logger) :
    IResponseAwarePipeStage<TRequest, TResponse>
    where TResponse : class
    where TRequest : class, IRequest<TResponse>
{
    /// <summary>
    /// Gets the logger instance used by this pipe stage.
    /// </summary>
    protected ILog Logger => logger;

    /// <summary>
    /// When overridden in a derived class, executes the internal logic of the pipe stage asynchronously.
    /// </summary>
    /// <param name="instanceId">A unique identifier for the current pipe instance.</param>
    /// <param name="request">The request to process.</param>
    /// <param name="response">The current response, or null if no earlier stage has produced one.</param>
    /// <param name="cancellationToken">A cancellation token to observe while waiting for the task to complete.</param>
    /// <returns>A task that represents the asynchronous operation, returning the stage result.</returns>
    protected abstract Task<StageResult<TRequest, TResponse>> ExecuteInternalAsync(
        Guid instanceId, TRequest request, TResponse? response, CancellationToken cancellationToken);

    /// <inheritdoc/>
    public Task<StageResult<TRequest, TResponse>> ExecuteAsync(
        Guid instanceId,
        TRequest request,
        TResponse? response,
        CancellationToken cancellationToken = default)
        => ExecuteInternalAsync(instanceId, request, response, cancellationToken);

    /// <summary>
    /// Executes the stage with no response, for a caller that does not track one.
    /// </summary>
    /// <param name="instanceId">A unique identifier for the current pipe instance.</param>
    /// <param name="request">The request to process.</param>
    /// <param name="cancellationToken">A cancellation token to observe while waiting for the task to complete.</param>
    /// <returns>A task that represents the asynchronous operation, returning the stage result.</returns>
    public Task<StageResult<TRequest, TResponse>> ExecuteAsync(
        Guid instanceId,
        TRequest request,
        CancellationToken cancellationToken = default)
        => ExecuteInternalAsync(instanceId, request, null, cancellationToken);
}
