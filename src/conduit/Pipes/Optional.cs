namespace conduit.Pipes;

/// <summary>
/// A response that may be absent: what a <see cref="Downstream{TResponse}"/> or <see cref="IValve{TRequest,TResponse}"/>
/// returns, and what a response-aware stage receives as the current response. Presence is tracked apart from the
/// value, so a value-type response such as <c>0</c> is never mistaken for no response (ADR-0031). A null reference
/// converts to <see cref="None"/>: it is no response, not a response of null.
/// </summary>
/// <typeparam name="T">The response type.</typeparam>
public readonly struct Optional<T>
{
    private readonly T _value;

    private Optional(T value)
    {
        _value = value;
        HasValue = true;
    }

    /// <summary>No response.</summary>
    public static Optional<T> None => default;

    /// <summary>Whether a response is present.</summary>
    public bool HasValue { get; }

    /// <summary>The response.</summary>
    /// <exception cref="InvalidOperationException">No response is present.</exception>
    public T Value => HasValue ? _value : throw new InvalidOperationException("No response is present.");

    /// <summary>Wraps a response; a null reference becomes <see cref="None"/>.</summary>
    public static implicit operator Optional<T>(T? value) => value is null ? None : new Optional<T>(value);
}
