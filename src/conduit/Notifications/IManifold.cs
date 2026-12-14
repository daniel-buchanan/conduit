namespace conduit.Notifications;

/// <summary>
/// One outlet ready to run for a publish: the outlet instance, and a delegate already bound to the notification.
/// </summary>
/// <param name="Outlet">The outlet that will handle the notification.</param>
/// <param name="RunAsync">Runs the outlet on the notification. Its failures already arrive in Conduit's form.</param>
public sealed record OutletRun(object Outlet, Func<CancellationToken, Task> RunAsync);

/// <summary>
/// Decides how a publish runs its outlets: one after another, all at once, or another way. Conduit's equivalent of
/// MediatR's <c>INotificationPublisher</c> (ADR-0027).
/// </summary>
public interface IManifold
{
    /// <summary>
    /// Runs the outlets for one publish.
    /// </summary>
    /// <param name="outlets">The outlets, most specific notification type first.</param>
    /// <param name="cancellationToken">The token for the publish.</param>
    /// <returns>
    /// A task that completes when the outlets have run. A manifold that runs outlets concurrently reports several
    /// failures as an <see cref="AggregateException"/> of them, which Conduit turns into one failure for the caller.
    /// </returns>
    Task DistributeAsync(IReadOnlyList<OutletRun> outlets, CancellationToken cancellationToken);
}
