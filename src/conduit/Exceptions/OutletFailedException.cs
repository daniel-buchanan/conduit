namespace conduit.Exceptions;

/// <summary>
/// The exception that is thrown when an outlet fails while a notification is published (ADR-0027). The outlet's own
/// exception is the inner exception; when several outlets fail together, it is an <see cref="AggregateException"/>
/// of them.
/// </summary>
public class OutletFailedException : Exception, IPassthroughException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="OutletFailedException"/> class with a default message.
    /// </summary>
    public OutletFailedException() : base("Outlet Failed during Publish") { }

    /// <summary>
    /// Initializes a new instance of the <see cref="OutletFailedException"/> class with a specified error message.
    /// </summary>
    /// <param name="message">The error message that explains the reason for the exception.</param>
    public OutletFailedException(string message) : base(message) { }

    /// <summary>
    /// Initializes a new instance of the <see cref="OutletFailedException"/> class with a specified error message and an inner exception.
    /// </summary>
    /// <param name="message">The error message that explains the reason for the exception.</param>
    /// <param name="inner">The exception that is the cause of the current exception.</param>
    public OutletFailedException(string message, Exception inner) : base(message, inner) { }
}
