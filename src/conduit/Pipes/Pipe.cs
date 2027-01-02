using System.Diagnostics;
using System.Runtime.ExceptionServices;
using conduit.common;
using conduit.Exceptions;
using conduit.logging;
using conduit.Pipes.Stages;

namespace conduit.Pipes;

/// <inheritdoc/>
/// <param name="logger">The logger to use for this pipe.</param>
/// <param name="provider">The service provider used to resolve stages, valves and exception handlers.</param>
/// <param name="valves">The closed valve types that wrap the handler stage, outermost first (ADR-0026).</param>
public abstract class Pipe<TRequest, TResponse>(
    ILog logger,
    IServiceProvider provider,
    Type[]? valves = null) : IPipe<TRequest, TResponse> 
    where TRequest : class, IRequest<TResponse> 
{
    /// <summary>
    /// Gets the logger instance used by this pipe.
    /// </summary>
    protected ILog Logger => logger;

    /// <inheritdoc/>
    public abstract Task<TResponse?> PushAsync(TRequest request, CancellationToken cancellationToken = default);

    /// <inheritdoc/>
    public abstract Task<DebugResult<TResponse?>> PushWithDebugAsync(TRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Execute an individual stage, with or without metrics, passing the response produced so far to a stage
    /// that implements <see cref="IResponseAwarePipeStage{TRequest,TResponse}"/>.
    /// </summary>
    /// <param name="index">The index of the stage.</param>
    /// <param name="instanceId">The ID of the pipe run.</param>
    /// <param name="stageType">The stage to be executed.</param>
    /// <param name="stageTimer">The timer being used for getting stage metrics.</param>
    /// <param name="request">The request being processed.</param>
    /// <param name="currentResponse">The response produced by earlier stages, or <see cref="Optional{T}.None"/> if none has produced one.</param>
    /// <param name="cancellationToken">A cancellation token.</param>
    /// <param name="withMetrics">Whether to provide metrics on the stage.</param>
    /// <returns>A record containing the Response, optionally the Metrics for the Stage, and whether execution short-circuited.</returns>
    /// <exception cref="StageNotFoundException">This exception will be thrown in the stage cannot be found.</exception>
    protected async Task<(Optional<TResponse> Response, StageMetric? Metric, bool ShortCircuited)> ExecuteStage(
        int index,
        Guid instanceId,
        Type stageType,
        Stopwatch? stageTimer,
        TRequest request,
        Optional<TResponse> currentResponse,
        CancellationToken cancellationToken,
        bool withMetrics)
    {
        stageTimer?.Restart();
        StageMetric? metric = null;
        Optional<TResponse> response;

        var stage = (IPipeStage<TRequest, TResponse>?)provider.GetService(stageType);
        var stageName = stageType.GetGenericName();
        if (stage == null)
            throw new StageNotFoundException($"Could not resolve stage of type {stageName}");

        var stageValves = stage is IRequestHandler ? ResolveValves() : [];

        logger.Debug($"[{instanceId}] {stageType.GetGenericName()} :: Executing stage {stageName}");

        stageTimer?.Stop();
        var prefetchDuration = stageTimer?.ElapsedMilliseconds;
        stageTimer?.Restart();

        try
        {
            response = stageValves.Length == 0
                ? Unwrap(request, await InvokeStage(stage, instanceId, request, currentResponse, cancellationToken))
                : await FlowThroughValves(stageValves, stage, instanceId, request, currentResponse, cancellationToken);

            stageTimer?.Stop();
            if (withMetrics)
                metric = new StageMetric(index, stageName, prefetchDuration ?? -1, stageTimer?.ElapsedMilliseconds ?? -1);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)
        {
            stageTimer?.Stop();
            logger.Error($"[{instanceId}] {stageType.GetGenericName()} :: Error while executing stage {stageName}", e);

            if (e is IPassthroughException) throw;

            var (handled, handledResponse) = await ExceptionHandlerRunner.RunAsync<TRequest, TResponse>(
                provider, request, e, stage, cancellationToken);

            if (!handled)
            {
                HandleUnsuccessfulResult(request, StageResult.WithException<TRequest, TResponse>(e, stageType));
            }

            response = handledResponse;
            if (withMetrics)
                metric = new StageMetric(index, stageName, prefetchDuration ?? -1, stageTimer?.ElapsedMilliseconds ?? -1);

            return (response, metric, true);
        }

        return (response, metric, false);
    }

    private IValve<TRequest, TResponse>[] ResolveValves()
        => (valves ?? []).Select(type => (IValve<TRequest, TResponse>?)provider.GetService(type)
                ?? throw new StageNotFoundException($"Could not resolve valve of type {type.GetGenericName()}"))
            .ToArray();

    /// <summary>
    /// Runs the handler stage inside its valves, outermost first. A valve that passes <c>default</c> as the token
    /// gives everything downstream the push's token.
    /// </summary>
    private async Task<Optional<TResponse>> FlowThroughValves(
        IValve<TRequest, TResponse>[] stageValves,
        IPipeStage<TRequest, TResponse> stage,
        Guid instanceId,
        TRequest request,
        Optional<TResponse> currentResponse,
        CancellationToken cancellationToken)
    {
        Downstream<TResponse> downstream = async token =>
            Unwrap(request, await InvokeStage(stage, instanceId, request, currentResponse, Effective(token)));

        for (var i = stageValves.Length - 1; i >= 0; i--)
        {
            var valve = stageValves[i];
            var inner = downstream;
            downstream = token => valve.ExecuteAsync(request, inner, Effective(token));
        }

        return await downstream(cancellationToken);

        CancellationToken Effective(CancellationToken token) => token == default ? cancellationToken : token;
    }

    private static Task<StageResult<TRequest, TResponse>> InvokeStage(
        IPipeStage<TRequest, TResponse> stage, Guid instanceId, TRequest request, Optional<TResponse> currentResponse, CancellationToken cancellationToken)
        => stage is IResponseAwarePipeStage<TRequest, TResponse> responseAware
            ? responseAware.ExecuteAsync(instanceId, request, currentResponse, cancellationToken)
            : stage.ExecuteAsync(instanceId, request, cancellationToken);

    /// <summary>
    /// The stage's response, or a throw if the stage was unsuccessful. A returned exception is treated exactly like a
    /// thrown one: rethrown (stack trace kept) so the caller's catch blocks apply cancellation, passthrough and
    /// exception-handler rules once.
    /// </summary>
    private Optional<TResponse> Unwrap(TRequest request, StageResult<TRequest, TResponse> stageResponse)
    {
        if (stageResponse.IsSuccessful) return stageResponse.HasResult ? stageResponse.Result : Optional<TResponse>.None;

        if (stageResponse.ValidationErrors.Length == 0 && stageResponse.Exception is not null)
            ExceptionDispatchInfo.Capture(stageResponse.Exception).Throw();

        HandleUnsuccessfulResult(request, stageResponse);
        return Optional<TResponse>.None; // unreachable: HandleUnsuccessfulResult always throws
    }

    private void HandleUnsuccessfulResult(TRequest request, StageResult<TRequest, TResponse> stageResponse)
    {
        if (stageResponse.ValidationErrors.Length != 0)
        {
            throw new ValidationFailedException(ValidationResult.WithFailure(request,
                stageResponse.ValidationErrors));
        }
        
        var message = $"Stage {stageResponse.StageType.GetGenericName()} Failed with Exception {stageResponse.Exception!.Message}";
        throw new StageFailedException(message, stageResponse.Exception);
    }
}