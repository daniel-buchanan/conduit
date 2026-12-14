namespace conduit;

/// <summary>
/// Marks a notification: an event published to every <see cref="IOutlet{TNotification}"/> that accepts it, including
/// outlets for its base classes and interfaces (ADR-0027). Unlike a request, it has no response and can't be pushed.
/// </summary>
public interface INotification;
