namespace conduit;

/// <summary>
/// The non-generic root of every outlet, used to find outlets when scanning an assembly.
/// Implement <see cref="IOutlet{TNotification}"/>, not this.
/// </summary>
public interface IOutlet;

/// <summary>
/// Receives every published notification of type <typeparamref name="TNotification"/>, or of a type derived from it.
/// An outlet for <see cref="INotification"/> receives every notification. Conduit's equivalent of MediatR's
/// <c>INotificationHandler</c> (ADR-0027).
/// </summary>
/// <typeparam name="TNotification">The notification type this outlet accepts.</typeparam>
public interface IOutlet<in TNotification> : IOutlet where TNotification : INotification
{
    /// <summary>
    /// Handles a published notification.
    /// </summary>
    /// <param name="notification">The notification being published.</param>
    /// <param name="cancellationToken">The token for the publish.</param>
    /// <returns>A task that completes when the outlet has handled the notification.</returns>
    Task HandleAsync(TNotification notification, CancellationToken cancellationToken);
}
