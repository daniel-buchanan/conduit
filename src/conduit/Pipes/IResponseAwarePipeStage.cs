using conduit.Pipes.Stages;

namespace conduit.Pipes;

/// <summary>
/// A pipe stage that also receives the response produced so far in the pipe, so a stage placed after the
/// handler (an audit, caching or notification stage) can read the handler's response.
/// </summary>
/// <remarks>
/// The pipe calls this overload, rather than <see cref="IPipeStage{TRequest,TResponse}.ExecuteAsync"/>, for any
/// stage that implements this interface. The response passed is the current response at that point: <see cref="Optional{T}.None"/>
/// before any stage has produced one, otherwise the latest response (see ADR-0005 on later stages overriding it).
/// </remarks>
/// <typeparam name="TRequest">The type of the request processed by this stage.</typeparam>
/// <typeparam name="TResponse">The type of the response produced by this stage.</typeparam>
public interface IResponseAwarePipeStage<TRequest, TResponse> : IPipeStage<TRequest, TResponse>
    where TRequest : class, IRequest<TResponse>
{
    /// <summary>
    /// Executes the pipe stage asynchronously with the response produced so far.
    /// </summary>
    /// <param name="instanceId">A unique identifier for the current pipe instance.</param>
    /// <param name="request">The request to process.</param>
    /// <param name="currentResponse">The current response, or <see cref="Optional{T}.None"/> if no earlier stage has produced one.</param>
    /// <param name="cancellationToken">A cancellation token to observe while waiting for the task to complete.</param>
    /// <returns>A task that represents the asynchronous operation, returning the stage result.</returns>
    Task<StageResult<TRequest, TResponse>> ExecuteAsync(
        Guid instanceId,
        TRequest request,
        Optional<TResponse> currentResponse,
        CancellationToken cancellationToken = default);
}
