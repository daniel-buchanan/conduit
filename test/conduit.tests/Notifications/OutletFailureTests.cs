using conduit.Exceptions;
using conduit.logging;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace conduit.tests.Notifications;

public class OutletFailureTests
{
    public class OrderShipped : INotification;

    public class InnerNotification : INotification;

    public class Trace
    {
        public List<string> Steps { get; } = [];
    }

    public static readonly InvalidOperationException Boom = new("boom");

    public class ThrowingOutlet : IOutlet<OrderShipped>
    {
        public async Task HandleAsync(OrderShipped notification, CancellationToken cancellationToken)
        {
            await Task.Yield();
            throw Boom;
        }
    }

    public class SynchronouslyThrowingOutlet : IOutlet<OrderShipped>
    {
        public Task HandleAsync(OrderShipped notification, CancellationToken cancellationToken)
            => throw Boom;
    }

    public class RecordingOutlet(Trace trace) : IOutlet<OrderShipped>
    {
        public Task HandleAsync(OrderShipped notification, CancellationToken cancellationToken)
        {
            trace.Steps.Add("recorded");
            return Task.CompletedTask;
        }
    }

    public class ConduitExceptionOutlet : IOutlet<OrderShipped>
    {
        public static readonly StageFailedException Failure = new("inner");

        public Task HandleAsync(OrderShipped notification, CancellationToken cancellationToken)
            => throw Failure;
    }

    public class NestedPublishingOutlet(IConduit conduit) : IOutlet<OrderShipped>
    {
        public Task HandleAsync(OrderShipped notification, CancellationToken cancellationToken)
            => conduit.PublishAsync(new InnerNotification(), cancellationToken);
    }

    public class ThrowingInnerOutlet : IOutlet<InnerNotification>
    {
        public Task HandleAsync(InnerNotification notification, CancellationToken cancellationToken)
            => throw Boom;
    }

    public class CancellationObservingOutlet : IOutlet<OrderShipped>
    {
        public Task HandleAsync(OrderShipped notification, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }
    }

    private static (IConduit Conduit, Trace Trace, Mock<ILog> Log) Build(Action<IConduitConfigurationBuilder> configure)
    {
        var services = new ServiceCollection();
        var trace = new Trace();
        var log = new Mock<ILog>();
        services.AddSingleton(trace);
        services.AddConduit(configure, log.Object);
        var root = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        return (root.CreateScope().ServiceProvider.GetRequiredService<IConduit>(), trace, log);
    }

    [Fact]
    public async Task PublishAsync_Should_Wrap_An_Outlet_Exception_In_OutletFailedException()
    {
        // Arrange
        var (conduit, _, _) = Build(c => c.RegisterOutlet<OrderShipped, ThrowingOutlet>());

        // Act
        var exception = await Assert.ThrowsAsync<OutletFailedException>(() => conduit.PublishAsync(new OrderShipped()));

        // Assert
        Assert.Same(Boom, exception.InnerException);
        Assert.Contains(nameof(ThrowingOutlet), exception.Message);
        Assert.Contains(nameof(OrderShipped), exception.Message);
    }

    [Fact]
    public async Task PublishAsync_Should_Stop_At_The_First_Failing_Outlet()
    {
        // Arrange
        var (conduit, trace, _) = Build(c => c
            .RegisterOutlet<OrderShipped, ThrowingOutlet>()
            .RegisterOutlet<OrderShipped, RecordingOutlet>());

        // Act
        await Assert.ThrowsAsync<OutletFailedException>(() => conduit.PublishAsync(new OrderShipped()));

        // Assert
        Assert.Empty(trace.Steps);
    }

    [Fact]
    public async Task PublishAsync_Should_Wrap_An_Outlet_That_Throws_Synchronously()
    {
        // Arrange
        var (conduit, trace, _) = Build(c => c
            .RegisterOutlet<OrderShipped, SynchronouslyThrowingOutlet>()
            .RegisterOutlet<OrderShipped, RecordingOutlet>());

        // Act
        var exception = await Assert.ThrowsAsync<OutletFailedException>(() => conduit.PublishAsync(new OrderShipped()));

        // Assert
        Assert.Same(Boom, exception.InnerException);
        Assert.Empty(trace.Steps);
    }

    [Fact]
    public async Task PublishAsync_Should_Pass_A_Conduit_Exception_Through_Unwrapped()
    {
        // Arrange
        var (conduit, _, _) = Build(c => c.RegisterOutlet<OrderShipped, ConduitExceptionOutlet>());

        // Act
        var exception = await Assert.ThrowsAsync<StageFailedException>(() => conduit.PublishAsync(new OrderShipped()));

        // Assert
        Assert.Same(ConduitExceptionOutlet.Failure, exception);
    }

    [Fact]
    public async Task PublishAsync_Should_Not_Double_Wrap_A_Nested_Publish_Failure()
    {
        // Arrange
        var (conduit, _, _) = Build(c => c
            .RegisterOutlet<OrderShipped, NestedPublishingOutlet>()
            .RegisterOutlet<InnerNotification, ThrowingInnerOutlet>());

        // Act
        var exception = await Assert.ThrowsAsync<OutletFailedException>(() => conduit.PublishAsync(new OrderShipped()));

        // Assert
        Assert.Same(Boom, exception.InnerException);
    }

    [Fact]
    public async Task PublishAsync_Should_Let_Caller_Cancellation_Through_Unwrapped()
    {
        // Arrange
        var (conduit, _, _) = Build(c => c.RegisterOutlet<OrderShipped, CancellationObservingOutlet>());
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        // Act
        var act = () => conduit.PublishAsync(new OrderShipped(), cancelled.Token);

        // Assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(act);
    }

    [Fact]
    public async Task PublishAsync_Should_Log_An_Outlet_Failure_At_Error()
    {
        // Arrange
        var (conduit, _, log) = Build(c => c.RegisterOutlet<OrderShipped, ThrowingOutlet>());

        // Act
        await Assert.ThrowsAsync<OutletFailedException>(() => conduit.PublishAsync(new OrderShipped()));

        // Assert
        log.Verify(l => l.Error(
            It.Is<string>(m => m.Contains(nameof(ThrowingOutlet)) && m.Contains(nameof(OrderShipped))), Boom), Times.Once);
    }

    [Fact]
    public async Task PublishAsync_Should_Not_Log_Caller_Cancellation_As_An_Error()
    {
        // Arrange
        var (conduit, _, log) = Build(c => c.RegisterOutlet<OrderShipped, CancellationObservingOutlet>());
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        // Act
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => conduit.PublishAsync(new OrderShipped(), cancelled.Token));

        // Assert
        log.Verify(l => l.Error(It.IsAny<string>(), It.IsAny<Exception>()), Times.Never);
    }

    [Fact]
    public async Task ConcurrentManifold_Should_Pass_A_Conduit_Exception_Through_When_Several_Outlets_Fail()
    {
        // Arrange: one outlet fails with an ordinary exception, the other with one of Conduit's own.
        var (conduit, _, _) = Build(c => c
            .UseManifold<conduit.Notifications.ConcurrentManifold>()
            .RegisterOutlet<OrderShipped, ThrowingOutlet>()
            .RegisterOutlet<OrderShipped, ConduitExceptionOutlet>());

        // Act
        var exception = await Assert.ThrowsAnyAsync<Exception>(() => conduit.PublishAsync(new OrderShipped()));

        // Assert: the Conduit exception wins, as it does for a single failing outlet.
        Assert.Same(ConduitExceptionOutlet.Failure, exception);
    }
}
