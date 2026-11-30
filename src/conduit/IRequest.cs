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
public interface IRequest<TResult> : IBaseRequest where TResult : class;

/// <summary>
/// A request with no meaningful response. Pushed like any other request; its pipe's response type is
/// <see cref="Unit"/>, and its handler derives from <see cref="RequestHandler{TRequest}"/> (ADR-0024).
/// </summary>
public interface IRequest : IRequest<Unit>;

/// <summary>
/// The response of a void <see cref="IRequest"/>. A class, not a struct, because responses must be reference types.
/// </summary>
public sealed class Unit
{
    /// <summary>The only <see cref="Unit"/> instance.</summary>
    public static readonly Unit Value = new();

    private Unit() { }
}
