namespace conduit.Exceptions;

/// <summary>
/// The exception that is thrown when a publish is cancelled by the caller's token and one or more outlets also failed
/// with something other than cancellation (ADR-0027). It is an <see cref="OperationCanceledException"/>, so
/// cancellation handling still catches it; the outlets' own exception is the inner exception, or an
/// <see cref="AggregateException"/> of them when several failed.
/// </summary>
public class OutletCancelledException : OperationCanceledException, IPassthroughException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="OutletCancelledException"/> class.
    /// </summary>
    /// <param name="message">The error message that explains the reason for the exception.</param>
    /// <param name="inner">The outlet failure, or an <see cref="AggregateException"/> of several.</param>
    /// <param name="token">The caller's cancelled token.</param>
    public OutletCancelledException(string message, Exception inner, CancellationToken token)
        : base(message, inner, token) { }
}
