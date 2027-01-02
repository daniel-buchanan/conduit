using conduit.Exceptions;
using conduit.logging;
using conduit.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace conduit.tests.Notifications;

public class PublishCancellationTests
{
    public class OrderShipped : INotification;

    public class Trace
    {
        public List<string> Steps { get; } = [];
        public CancellationTokenSource Source { get; } = new();
    }

    public static readonly InvalidOperationException Boom = new("boom");
    public static readonly InvalidOperationException BoomB = new("boom B");

    /// <summary>Cancels the publish's token, then completes normally.</summary>
    public class CancellingOutlet(Trace trace) : IOutlet<OrderShipped>
    {
        public Task HandleAsync(OrderShipped notification, CancellationToken cancellationToken)
        {
            trace.Steps.Add("cancelling");
            trace.Source.Cancel();
            return Task.CompletedTask;
        }
    }

    /// <summary>Ignores the token entirely.</summary>
    public class OblivousOutlet(Trace trace) : IOutlet<OrderShipped>
    {
        public Task HandleAsync(OrderShipped notification, CancellationToken cancellationToken)
        {
            lock (trace) trace.Steps.Add("oblivious");
            return Task.CompletedTask;
        }
    }

    /// <summary>Cancels the publish's token, then fails with something other than cancellation.</summary>
    public class CancelThenFailOutlet(Trace trace) : IOutlet<OrderShipped>
    {
        public Task HandleAsync(OrderShipped notification, CancellationToken cancellationToken)
        {
            trace.Source.Cancel();
            throw Boom;
        }
    }

    public static readonly StageFailedException ConduitFailure = new("inner push failed");

    /// <summary>Cancels the publish's token, then fails with one of Conduit's own exceptions.</summary>
    public class CancelThenConduitFailureOutlet(Trace trace) : IOutlet<OrderShipped>
    {
        public async Task HandleAsync(OrderShipped notification, CancellationToken cancellationToken)
        {
            await Task.Yield();
            trace.Source.Cancel();
            throw ConduitFailure;
        }
    }

    /// <summary>Waits for the token to be cancelled, then fails with something other than cancellation.</summary>
    public class FailAfterCancelOutlet(Trace trace) : IOutlet<OrderShipped>
    {
        public async Task HandleAsync(OrderShipped notification, CancellationToken cancellationToken)
        {
            await Task.Yield();
            trace.Source.Cancel();
            throw Boom;
        }
    }

    public class FailAfterCancelOutletB(Trace trace) : IOutlet<OrderShipped>
    {
        public async Task HandleAsync(OrderShipped notification, CancellationToken cancellationToken)
        {
            await Task.Yield();
            trace.Source.Cancel();
            throw BoomB;
        }
    }

    /// <summary>Observes the token, so a cancelled publish cancels it.</summary>
    public class ObservingOutlet : IOutlet<OrderShipped>
    {
        public async Task HandleAsync(OrderShipped notification, CancellationToken cancellationToken)
        {
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    /// <summary>Runs every outlet, then reports all their exceptions together in one AggregateException.</summary>
    public sealed class CollectingManifold : IManifold
    {
        public async Task DistributeAsync(IReadOnlyList<OutletRun> outlets, CancellationToken cancellationToken)
        {
            var failures = new List<Exception>();
            foreach (var outlet in outlets)
            {
                try { await outlet.RunAsync(cancellationToken); }
                catch (Exception e) { failures.Add(e); }
            }

            if (failures.Count > 0) throw new AggregateException(failures);
        }
    }

    private static (IConduit Conduit, Trace Trace) Build(Action<IConduitConfigurationBuilder> configure)
    {
        var services = new ServiceCollection();
        var trace = new Trace();
        services.AddSingleton(trace);
        services.AddConduit(configure, new Mock<ILog>().Object);
        var root = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        return (root.CreateScope().ServiceProvider.GetRequiredService<IConduit>(), trace);
    }

    [Fact]
    public async Task SequentialManifold_Should_Run_No_Further_Outlets_Once_The_Caller_Cancels()
    {
        // Arrange: the first outlet cancels the publish; the second ignores its token.
        var (conduit, trace) = Build(c => c
            .RegisterOutlet<OrderShipped, CancellingOutlet>()
            .RegisterOutlet<OrderShipped, OblivousOutlet>());

        // Act
        var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => conduit.PublishAsync(new OrderShipped(), trace.Source.Token));

        // Assert
        Assert.Equal(["cancelling"], trace.Steps);
        Assert.Equal(trace.Source.Token, exception.CancellationToken);
    }

    [Fact]
    public async Task ConcurrentManifold_Should_Start_No_Outlets_When_The_Caller_Has_Already_Cancelled()
    {
        // Arrange
        var (conduit, trace) = Build(c => c
            .UseManifold<ConcurrentManifold>()
            .RegisterOutlet<OrderShipped, OblivousOutlet>());
        trace.Source.Cancel();

        // Act
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => conduit.PublishAsync(new OrderShipped(), trace.Source.Token));

        // Assert
        Assert.Empty(trace.Steps);
    }

    [Fact]
    public async Task SequentialManifold_Should_Report_An_Outlet_Failure_After_Cancellation_As_OutletCancelledException()
    {
        // Arrange
        var (conduit, trace) = Build(c => c.RegisterOutlet<OrderShipped, CancelThenFailOutlet>());

        // Act
        var exception = await Assert.ThrowsAsync<OutletCancelledException>(
            () => conduit.PublishAsync(new OrderShipped(), trace.Source.Token));

        // Assert: still a cancellation for catch blocks, carrying the failure the caller would otherwise lose.
        Assert.IsAssignableFrom<OperationCanceledException>(exception);
        Assert.Equal(trace.Source.Token, exception.CancellationToken);
        Assert.Same(Boom, exception.InnerException);
    }

    [Fact]
    public async Task ConcurrentManifold_Should_Report_A_Failure_Among_Cancellations_As_OutletCancelledException()
    {
        // Arrange: one outlet cancels the publish and fails; the other is cancelled.
        var (conduit, trace) = Build(c => c
            .UseManifold<ConcurrentManifold>()
            .RegisterOutlet<OrderShipped, FailAfterCancelOutlet>()
            .RegisterOutlet<OrderShipped, ObservingOutlet>());

        // Act
        var exception = await Assert.ThrowsAsync<OutletCancelledException>(
            () => conduit.PublishAsync(new OrderShipped(), trace.Source.Token));

        // Assert
        Assert.Equal(trace.Source.Token, exception.CancellationToken);
        Assert.Same(Boom, exception.InnerException);
    }

    [Fact]
    public async Task ConcurrentManifold_Should_Report_Several_Failures_After_Cancellation_In_One_OutletCancelledException()
    {
        // Arrange
        var (conduit, trace) = Build(c => c
            .UseManifold<ConcurrentManifold>()
            .RegisterOutlet<OrderShipped, FailAfterCancelOutlet>()
            .RegisterOutlet<OrderShipped, FailAfterCancelOutletB>());

        // Act
        var exception = await Assert.ThrowsAsync<OutletCancelledException>(
            () => conduit.PublishAsync(new OrderShipped(), trace.Source.Token));

        // Assert
        var aggregate = Assert.IsType<AggregateException>(exception.InnerException);
        Assert.Equal(2, aggregate.InnerExceptions.Count);
        Assert.Contains(Boom, aggregate.InnerExceptions);
        Assert.Contains(BoomB, aggregate.InnerExceptions);
    }

    [Fact]
    public async Task SequentialManifold_Should_Report_A_Conduit_Exception_After_Cancellation_As_OutletCancelledException()
    {
        // Arrange
        var (conduit, trace) = Build(c => c.RegisterOutlet<OrderShipped, CancelThenConduitFailureOutlet>());

        // Act
        var exception = await Assert.ThrowsAsync<OutletCancelledException>(
            () => conduit.PublishAsync(new OrderShipped(), trace.Source.Token));

        // Assert: the same as the concurrent manifold, so the manifold choice doesn't change what the caller sees.
        Assert.Same(ConduitFailure, exception.InnerException);
    }

    [Fact]
    public async Task ConcurrentManifold_Should_Report_A_Conduit_Exception_After_Cancellation_As_OutletCancelledException()
    {
        // Arrange
        var (conduit, trace) = Build(c => c
            .UseManifold<ConcurrentManifold>()
            .RegisterOutlet<OrderShipped, CancelThenConduitFailureOutlet>()
            .RegisterOutlet<OrderShipped, ObservingOutlet>());

        // Act
        var exception = await Assert.ThrowsAsync<OutletCancelledException>(
            () => conduit.PublishAsync(new OrderShipped(), trace.Source.Token));

        // Assert
        Assert.Same(ConduitFailure, exception.InnerException);
    }

    [Fact]
    public async Task A_Custom_Manifold_Reporting_Only_Cancellations_Should_Surface_A_Plain_Cancellation()
    {
        // Arrange: IManifold is public, and a custom one may aggregate its outlets' cancellations.
        var (conduit, trace) = Build(c => c
            .UseManifold<CollectingManifold>()
            .RegisterOutlet<OrderShipped, CancellingOutlet>()
            .RegisterOutlet<OrderShipped, ObservingOutlet>());

        // Act
        var exception = await Assert.ThrowsAsync<OperationCanceledException>(
            () => conduit.PublishAsync(new OrderShipped(), trace.Source.Token));

        // Assert: no outlet failed, so there is nothing to carry in an OutletCancelledException.
        Assert.Equal(trace.Source.Token, exception.CancellationToken);
    }
}
