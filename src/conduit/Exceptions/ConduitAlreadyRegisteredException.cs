namespace conduit.Exceptions;

/// <summary>
/// The exception that is thrown when <c>AddConduit</c> is called on a service collection that already has Conduit
/// (ADR-0028).
/// </summary>
public class ConduitAlreadyRegisteredException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ConduitAlreadyRegisteredException"/> class with a default message.
    /// </summary>
    public ConduitAlreadyRegisteredException()
        : base("Conduit has already been added to this service collection. Configure everything in one AddConduit call.") { }
}
