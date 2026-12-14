namespace conduit.Notifications;

/// <summary>
/// Runs outlets one after another, in order, and stops at the first failure. The default manifold. MediatR's
/// <c>ForeachAwaitPublisher</c>.
/// </summary>
public sealed class SequentialManifold : IManifold
{
    /// <inheritdoc/>
    public async Task DistributeAsync(IReadOnlyList<OutletRun> outlets, CancellationToken cancellationToken)
    {
        foreach (var outlet in outlets)
            await outlet.RunAsync(cancellationToken);
    }
}
