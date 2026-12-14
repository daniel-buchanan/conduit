namespace conduit.Notifications;

/// <summary>
/// Starts every outlet, then waits for them all. MediatR's <c>TaskWhenAllPublisher</c>. The outlets share the
/// caller's scope, so a scoped service that doesn't allow parallel use, such as an EF Core <c>DbContext</c>, fails
/// when two outlets use it at once.
/// </summary>
public sealed class ConcurrentManifold : IManifold
{
    /// <inheritdoc/>
    public async Task DistributeAsync(IReadOnlyList<OutletRun> outlets, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var all = Task.WhenAll(outlets.Select(outlet => outlet.RunAsync(cancellationToken)));
        try
        {
            await all;
        }
        catch when (all.Exception is not null)
        {
            // await surfaces only the first failure; report every one, as IManifold asks. A run where every outlet
            // was cancelled has no Exception, and its cancellation rethrows as is.
            throw all.Exception;
        }
    }
}
