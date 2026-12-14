using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.ExceptionServices;
using conduit.common;
using conduit.Exceptions;
using conduit.logging;
using conduit.Notifications;
using conduit.Pipes;
using Microsoft.Extensions.DependencyInjection;

namespace conduit;

/// <summary>
/// Represents the main entry point for pushing requests through the Conduit system.
/// This class orchestrates the discovery and execution of appropriate pipes for incoming requests.
/// </summary>
/// <param name="provider">The service provider used to resolve pipe instances.</param>
public class Conduit(IServiceProvider provider) : IConduit
{
    /// <inheritdoc/>
    public async Task<TResponse?> PushAsync<TResponse>(
        IRequest<TResponse> request, 
        CancellationToken cancellationToken = default)
        where TResponse : class
        => await PushInternalAsync<TResponse, TResponse>(
            nameof(IPipe<IRequest<TResponse>,TResponse>.PushAsync), 
            request,
            cancellationToken);

    /// <inheritdoc/>
    public async Task<DebugResult<TResponse?>> PushWithDebugAsync<TResponse>(
        IRequest<TResponse> request, 
        CancellationToken cancellationToken = default) where TResponse : class 
        => (await PushInternalAsync<DebugResult<TResponse>, TResponse>(
            nameof(IPipe<IRequest<TResponse>,TResponse>.PushWithDebugAsync), 
            request,
            cancellationToken))!;

    /// <inheritdoc/>
    public Task<object?> PushObjectAsync(object request, CancellationToken cancellationToken = default)
        => PushRuntimeTyped<object?>(nameof(PushAsObjectAsync), request, cancellationToken);

    /// <inheritdoc/>
    public Task<DebugResult<object?>> PushObjectWithDebugAsync(
        object request,
        CancellationToken cancellationToken = default)
        => PushRuntimeTyped<DebugResult<object?>>(nameof(PushWithDebugAsObjectAsync), request, cancellationToken);

    /// <summary>
    /// Closes <paramref name="typedMethod"/> over the request's response type and calls it, so a runtime-typed push
    /// goes through the same typed path as a compile-time one. Async, so an invalid request faults the returned
    /// task, as it does for <see cref="PushAsync{TResponse}"/>.
    /// </summary>
    private async Task<T> PushRuntimeTyped<T>(string typedMethod, object request, CancellationToken cancellationToken)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));

        var requestType = request.GetType();
        var responseTypes = requestType.GetInterfaces()
            .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequest<>))
            .Select(i => i.GetGenericArguments()[0])
            .ToArray();
        if (responseTypes.Length != 1)
            throw new ArgumentException(
                $"{requestType.GetGenericName()} must implement exactly one IRequest<TResponse> to be pushed without " +
                $"a compile-time response type, but implements {responseTypes.Length}.", nameof(request));

        var method = typeof(Conduit)
            .GetMethod(typedMethod, BindingFlags.NonPublic | BindingFlags.Instance)!
            .MakeGenericMethod(responseTypes[0]);
        return await (Task<T>)method.Invoke(this, [request, cancellationToken])!;
    }

    private async Task<object?> PushAsObjectAsync<TResponse>(
        IRequest<TResponse> request,
        CancellationToken cancellationToken)
        where TResponse : class
        => await PushAsync(request, cancellationToken);

    private async Task<DebugResult<object?>> PushWithDebugAsObjectAsync<TResponse>(
        IRequest<TResponse> request,
        CancellationToken cancellationToken)
        where TResponse : class
    {
        var result = await PushWithDebugAsync(request, cancellationToken);
        return new DebugResult<object?>(result.Response, result.OverallDurationMs, result.Metrics, result.ShortCircuited);
    }

    private async Task<T?> PushInternalAsync<T, TResponse>(
        string pushMethod, 
        IRequest<TResponse> request, 
        CancellationToken cancellationToken = default)
        where TResponse : class
    {
        var requestType = request.GetType();
        var responseType = typeof(TResponse);
        var pipeType = typeof(IPipe<,>);
        var pipeGenericType = pipeType.MakeGenericType(requestType, responseType);
        
        var pipe = provider.GetService(pipeGenericType);
        if (pipe is null)
            throw new PipeNotFoundException($"Implementation for Pipe {pipeGenericType.GetGenericName()} not found");

        var method = pipeGenericType.GetMethod(pushMethod);
        var result = await ((Task<T?>)method?.Invoke(pipe, [request, cancellationToken])!)!;
        return result;
    }

    /// <inheritdoc/>
    public async Task PublishAsync<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
        where TNotification : INotification
        => await PublishCoreAsync(notification, cancellationToken);

    /// <inheritdoc/>
    public async Task PublishObjectAsync(object notification, CancellationToken cancellationToken = default)
        => await PublishCoreAsync(notification, cancellationToken);

    /// <summary>
    /// Runs every outlet for the notification's runtime type, base classes and interfaces (most specific first) through the registered <see cref="IManifold"/>.
    /// Async, so an invalid notification faults the returned task rather than throwing from the call.
    /// </summary>
    private async Task PublishCoreAsync(object? notification, CancellationToken cancellationToken)
    {
        if (notification is null) throw new ArgumentNullException(nameof(notification));
        if (notification is not INotification)
            throw new ArgumentException(
                $"{notification.GetType().GetGenericName()} must implement INotification to be published.", nameof(notification));

        var logger = provider.GetRequiredService<ILog>();
        var publishId = Guid.NewGuid();
        var type = notification.GetType();
        var typeName = type.GetGenericName();

        var runs = new List<OutletRun>();
        foreach (var level in NotificationTypes.Of(type))
        {
            var run = OutletInvoker(level);
            foreach (var outlet in provider.GetServices(typeof(IOutlet<>).MakeGenericType(level)).OfType<object>())
            {
                var outletName = outlet.GetType().GetGenericName();
                runs.Add(new OutletRun(outlet, async token =>
                {
                    logger.Debug($"[{publishId}] {outletName} :: Running outlet for {typeName}");
                    try
                    {
                        await run(outlet, notification, token);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception e)
                    {
                        logger.Error($"[{publishId}] {outletName} :: Outlet failed for {typeName}", e);
                        if (e is IPassthroughException) throw;
                        throw new OutletFailedException($"Outlet {outletName} failed for notification {typeName}: {e.Message}", e);
                    }
                }));
            }
        }

        logger.Debug($"[{publishId}] Publishing {typeName} to {runs.Count} outlet(s)");
        try
        {
            await provider.GetRequiredService<IManifold>().DistributeAsync(runs, cancellationToken);
        }
        catch (AggregateException aggregate)
        {
            ThrowCollapsed(aggregate, typeName, cancellationToken);
        }
        catch (Exception failure) when (cancellationToken.IsCancellationRequested && failure is not OperationCanceledException)
        {
            // A sequential run's failure after the caller cancelled, Conduit exceptions included, as ThrowCollapsed
            // does for a concurrent run, so the manifold choice doesn't change what the caller sees.
            throw Cancelled(typeName, [failure], cancellationToken);
        }
    }

    /// <summary>
    /// What the caller sees once they cancelled: the cancellation, or an <see cref="OutletCancelledException"/>
    /// carrying every outlet failure that wasn't itself a cancellation.
    /// </summary>
    private static OperationCanceledException Cancelled(
        string typeName, IEnumerable<Exception> failures, CancellationToken cancellationToken)
    {
        var outletFailures = Originals(failures.Where(e => e is not OperationCanceledException)).ToArray();
        return outletFailures.Length switch
        {
            0 => new OperationCanceledException(cancellationToken),
            1 => new OutletCancelledException(
                $"Publish of {typeName} was cancelled, and an outlet failed: {outletFailures[0].Message}",
                outletFailures[0], cancellationToken),
            _ => new OutletCancelledException(
                $"Publish of {typeName} was cancelled, and {outletFailures.Length} outlets failed",
                new AggregateException(outletFailures), cancellationToken),
        };
    }

    /// <summary>
    /// Turns several outlet failures from a concurrent manifold into the one exception the caller sees (ADR-0027):
    /// caller cancellation if the publish was cancelled (an <see cref="OutletCancelledException"/> if outlets also failed),
    /// the failure itself if there was only one, a Conduit
    /// exception unwrapped, or one <see cref="OutletFailedException"/> holding every original exception.
    /// </summary>
    private static void ThrowCollapsed(AggregateException aggregate, string typeName, CancellationToken cancellationToken)
    {
        var failures = aggregate.Flatten().InnerExceptions;
        if (cancellationToken.IsCancellationRequested)
            throw Cancelled(typeName, failures, cancellationToken);

        if (failures.Count == 1)
            ExceptionDispatchInfo.Capture(failures[0]).Throw();

        var passthrough = failures.FirstOrDefault(e => e is IPassthroughException and not OutletFailedException);
        if (passthrough is not null)
            ExceptionDispatchInfo.Capture(passthrough).Throw();

        throw new OutletFailedException(
            $"{failures.Count} outlets failed for notification {typeName}", new AggregateException(Originals(failures)));
    }

    /// <summary>
    /// The exceptions the outlets themselves threw, with Conduit's wrapping removed. A failure that already holds
    /// several, such as a nested publish's, contributes each of them, so the caller gets one flat list.
    /// </summary>
    private static IEnumerable<Exception> Originals(IEnumerable<Exception> failures)
        => failures.SelectMany(e => e is OutletFailedException { InnerException: { } original }
            ? original is AggregateException several ? several.Flatten().InnerExceptions : [original]
            : (IEnumerable<Exception>)[e]);

    private static readonly ConcurrentDictionary<Type, Func<object, object, CancellationToken, Task>> OutletInvokers = new();

    /// <summary>
    /// A delegate that calls <c>IOutlet&lt;N&gt;.HandleAsync</c> on an outlet resolved as <c>object</c>. A delegate, not
    /// <see cref="MethodBase.Invoke(object, object[])"/>, so an outlet's exception isn't wrapped in a
    /// <see cref="TargetInvocationException"/>.
    /// </summary>
    private static Func<object, object, CancellationToken, Task> OutletInvoker(Type notificationType)
        => OutletInvokers.GetOrAdd(notificationType, n => (Func<object, object, CancellationToken, Task>)typeof(Conduit)
            .GetMethod(nameof(RunOutlet), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(n)
            .CreateDelegate(typeof(Func<object, object, CancellationToken, Task>)));

    private static Task RunOutlet<TNotification>(object outlet, object notification, CancellationToken cancellationToken)
        where TNotification : INotification
        => ((IOutlet<TNotification>)outlet).HandleAsync((TNotification)notification, cancellationToken);
}
