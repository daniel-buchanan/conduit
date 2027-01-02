namespace conduit;

/// <summary>
/// Non-generic base of every request, typed or void, for code that handles requests without knowing their
/// response type — e.g. a collection of mixed requests pushed with <see cref="IConduit.PushObjectAsync"/>.
/// </summary>
public interface IBaseRequest;

/// <summary>
/// Represents a request that can be processed by the Conduit system.
/// </summary>
/// <typeparam name="TResult">The type of the result expected from the request.</typeparam>
public interface IRequest<TResult> : IBaseRequest;

/// <summary>
/// A request with no meaningful response. Pushed like any other request; its pipe's response type is
/// <see cref="Unit"/>, and its handler derives from <see cref="RequestHandler{TRequest}"/> (ADR-0024).
/// </summary>
public interface IRequest : IRequest<Unit>;

/// <summary>
/// The response of a void <see cref="IRequest"/>. A struct with a single value, so <c>default(Unit)</c> is
/// <see cref="Value"/> and a void request can never be missing a response (ADR-0031).
/// </summary>
public readonly struct Unit : IEquatable<Unit>
{
    /// <summary>The only <see cref="Unit"/> value.</summary>
    public static readonly Unit Value = default;

    /// <inheritdoc/>
    public bool Equals(Unit other) => true;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is Unit;

    /// <inheritdoc/>
    public override int GetHashCode() => 0;

    /// <summary>Every <see cref="Unit"/> equals every other.</summary>
    public static bool operator ==(Unit left, Unit right) => true;

    /// <summary>No <see cref="Unit"/> differs from another.</summary>
    public static bool operator !=(Unit left, Unit right) => false;
}
