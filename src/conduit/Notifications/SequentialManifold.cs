namespace conduit.Notifications;

/// <summary>
/// Runs outlets one after another, in order, and stops at the first failure, or once the caller cancels. The default manifold. MediatR's
/// <c>ForeachAwaitPublisher</c>.
/// </summary>
public sealed class SequentialManifold : IManifold
{
    /// <inheritdoc/>
    public async Task DistributeAsync(IReadOnlyList<OutletRun> outlets, CancellationToken cancellationToken)
    {
        foreach (var outlet in outlets)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await outlet.RunAsync(cancellationToken);
        }
    }
}
