using System.Diagnostics;
using System.Runtime.ExceptionServices;
using conduit.common;
using conduit.Exceptions;
using conduit.logging;
using conduit.Pipes.Stages;

namespace conduit.Pipes;

/// <inheritdoc/>
public abstract class Pipe<TRequest, TResponse>(
    ILog logger,
    IServiceProvider provider) : IPipe<TRequest, TResponse> 
    where TRequest : class, IRequest<TResponse> 
    where TResponse : class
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
    /// Execute an individual stage, with or without metrics.
    /// </summary>
    /// <param name="index">The index of the stage.</param>
    /// <param name="instanceId">The ID of the pipe run.</param>
    /// <param name="stageType">The stage to be executed.</param>
    /// <param name="stageTimer">The timer being used for getting stage metrics.</param>
    /// <param name="request">The request being processed.</param>
    /// <param name="cancellationToken">A cancellation token.</param>
    /// <param name="withMetrics">Whether to provide metrics on the stage.</param>
    /// <returns>A record containing the Response, optionally the Metrics for the Stage, and whether execution short-circuited.</returns>
    /// <exception cref="StageNotFoundException">This exception will be thrown in the stage cannot be found.</exception>
    protected Task<(TResponse? Response, StageMetric? Metric, bool ShortCircuited)> ExecuteStage(
        int index,
        Guid instanceId,
        Type stageType,
        Stopwatch? stageTimer,
        TRequest request,
        CancellationToken cancellationToken,
        bool withMetrics)
        => ExecuteStage(index, instanceId, stageType, stageTimer, request, currentResponse: null, cancellationToken, withMetrics);

    /// <summary>
    /// Execute an individual stage, with or without metrics, passing the response produced so far to a stage
    /// that implements <see cref="IResponseAwarePipeStage{TRequest,TResponse}"/>.
    /// </summary>
    /// <param name="index">The index of the stage.</param>
    /// <param name="instanceId">The ID of the pipe run.</param>
    /// <param name="stageType">The stage to be executed.</param>
    /// <param name="stageTimer">The timer being used for getting stage metrics.</param>
    /// <param name="request">The request being processed.</param>
    /// <param name="currentResponse">The response produced by earlier stages, or null if none has produced one.</param>
    /// <param name="cancellationToken">A cancellation token.</param>
    /// <param name="withMetrics">Whether to provide metrics on the stage.</param>
    /// <returns>A record containing the Response, optionally the Metrics for the Stage, and whether execution short-circuited.</returns>
    /// <exception cref="StageNotFoundException">This exception will be thrown in the stage cannot be found.</exception>
    protected async Task<(TResponse? Response, StageMetric? Metric, bool ShortCircuited)> ExecuteStage(
        int index,
        Guid instanceId,
        Type stageType,
        Stopwatch? stageTimer,
        TRequest request,
        TResponse? currentResponse,
        CancellationToken cancellationToken,
        bool withMetrics)
    {
        stageTimer?.Restart();
        StageMetric? metric = null;
        TResponse? response = null;

        var stage = (IPipeStage<TRequest, TResponse>?)provider.GetService(stageType);
        var stageName = stageType.GetGenericName();
        if (stage == null)
            throw new StageNotFoundException($"Could not resolve stage of type {stageName}");

        logger.Debug($"[{instanceId}] {stageType.GetGenericName()} :: Executing stage {stageName}");

        stageTimer?.Stop();
        var prefetchDuration = stageTimer?.ElapsedMilliseconds;
        stageTimer?.Restart();

        try
        {
            var stageResponse = stage is IResponseAwarePipeStage<TRequest, TResponse> responseAware
                ? await responseAware.ExecuteAsync(instanceId, request, currentResponse, cancellationToken)
                : await stage.ExecuteAsync(instanceId, request, cancellationToken);

            if (!stageResponse.IsSuccessful)
            {
                // A returned exception is treated exactly like a thrown one: rethrow it (stack trace kept) so
                // the catch blocks below apply cancellation, passthrough and exception-handler rules once.
                if (stageResponse.ValidationErrors.Length == 0 && stageResponse.Exception is not null)
                    ExceptionDispatchInfo.Capture(stageResponse.Exception).Throw();

                HandleUnsuccessfulResult(request, stageResponse);
            }
            response ??= stageResponse.Result;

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