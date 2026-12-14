namespace conduit;

/// <summary>
/// Publishes notifications to their outlets: the publish half of <see cref="IConduit"/>, for code that only publishes.
/// Conduit's equivalent of MediatR's <c>IPublisher</c> (ADR-0029).
/// </summary>
public interface ISprinkler
{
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
