using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.ExceptionServices;
using conduit.common;
using conduit.Exceptions;
using conduit.logging;
using Microsoft.Extensions.DependencyInjection;

namespace conduit.Notifications;

/// <summary>
/// Publishes a notification to its outlets for <see cref="Conduit"/> (ADR-0027): finds the outlets by notification type,
/// binds and wraps each one, hands them to the <see cref="IManifold"/>, and turns what fails into what the caller sees.
/// </summary>
/// <param name="provider">The caller's service provider, used to resolve outlets, the manifold and the logger.</param>
internal sealed class Publication(IServiceProvider provider)
{
    /// <summary>
    /// Runs every outlet for the notification's runtime type, base classes and interfaces (most specific first) through the registered <see cref="IManifold"/>.
    /// Async, so an invalid notification faults the returned task rather than throwing from the call.
    /// </summary>
    public async Task PublishAsync(object? notification, CancellationToken cancellationToken)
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
        => OutletInvokers.GetOrAdd(notificationType, n => (Func<object, object, CancellationToken, Task>)typeof(Publication)
            .GetMethod(nameof(RunOutlet), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(n)
            .CreateDelegate(typeof(Func<object, object, CancellationToken, Task>)));

    private static Task RunOutlet<TNotification>(object outlet, object notification, CancellationToken cancellationToken)
        where TNotification : INotification
        => ((IOutlet<TNotification>)outlet).HandleAsync((TNotification)notification, cancellationToken);
}
