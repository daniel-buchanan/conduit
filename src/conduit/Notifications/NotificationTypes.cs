using System.Collections.Concurrent;

namespace conduit.Notifications;

/// <summary>
/// The notification types whose outlets receive a notification of a given runtime type, most specific first
/// (ADR-0027). Cached per runtime type.
/// </summary>
internal static class NotificationTypes
{
    private static readonly ConcurrentDictionary<Type, Type[]> Cache = new();

    /// <summary>
    /// The type itself; then its base classes that implement <see cref="INotification"/>, nearest first; then its
    /// interfaces assignable to <see cref="INotification"/>, <see cref="INotification"/> included.
    /// </summary>
    public static Type[] Of(Type notificationType) => Cache.GetOrAdd(notificationType, Build);

    private static Type[] Build(Type type)
    {
        var types = new List<Type> { type };
        for (var b = type.BaseType; b is not null && typeof(INotification).IsAssignableFrom(b); b = b.BaseType)
            types.Add(b);
        types.AddRange(type.GetInterfaces().Where(typeof(INotification).IsAssignableFrom));
        return types.ToArray();
    }
}
