using conduit.Exceptions;
using conduit.logging;
using conduit.Notifications;
using conduit.Pipes.Stages;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace conduit.tests.Notifications;

public class ManifoldTests
{
    public class OrderShipped : INotification;

    public class Trace
    {
        public List<string> Steps { get; } = [];
        public List<Type> OutletTypes { get; } = [];
    }

    public class Gate
    {
        private int _started;
        private readonly TaskCompletionSource<bool> _bothStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task ArriveAsync()
        {
            if (Interlocked.Increment(ref _started) == 2) _bothStarted.SetResult(true);
            return _bothStarted.Task;
        }
    }

    public static readonly InvalidOperationException BoomA = new("boom A");
    public static readonly InvalidOperationException BoomB = new("boom B");

    public class A(Trace trace) : IOutlet<OrderShipped>
    {
        public Task HandleAsync(OrderShipped notification, CancellationToken cancellationToken)
        {
            trace.Steps.Add("A");
            return Task.CompletedTask;
        }
    }

    public class B(Trace trace) : IOutlet<OrderShipped>
    {
        public async Task HandleAsync(OrderShipped notification, CancellationToken cancellationToken)
        {
            await Task.Yield();
            lock (trace) trace.Steps.Add("B");
        }
    }

    public class GateOutlet1(Gate gate) : IOutlet<OrderShipped>
    {
        public Task HandleAsync(OrderShipped notification, CancellationToken cancellationToken) => gate.ArriveAsync();
    }

    public class GateOutlet2(Gate gate) : IOutlet<OrderShipped>
    {
        public Task HandleAsync(OrderShipped notification, CancellationToken cancellationToken) => gate.ArriveAsync();
    }

    public class ThrowingA : IOutlet<OrderShipped>
    {
        public async Task HandleAsync(OrderShipped notification, CancellationToken cancellationToken)
        {
            await Task.Yield();
            throw BoomA;
        }
    }

    public class ThrowingB : IOutlet<OrderShipped>
    {
        public async Task HandleAsync(OrderShipped notification, CancellationToken cancellationToken)
        {
            await Task.Yield();
            throw BoomB;
        }
    }

    public static readonly ValidationFailedException Invalid =
        new(ValidationResult.WithFailure(new OrderShipped(), [new ValidationError("OrderId", "required")]));

    /// <summary>Fails as an outlet does when a request it pushes fails validation.</summary>
    public class InvalidPushOutlet : IOutlet<OrderShipped>
    {
        public async Task HandleAsync(OrderShipped notification, CancellationToken cancellationToken)
        {
            await Task.Yield();
            throw Invalid;
        }
    }

    public class InnerNotification : INotification;

    public static readonly InvalidOperationException InnerBoomX = new("inner X");
    public static readonly InvalidOperationException InnerBoomY = new("inner Y");

    public class InnerX : IOutlet<InnerNotification>
    {
        public async Task HandleAsync(InnerNotification notification, CancellationToken cancellationToken)
        {
            await Task.Yield();
            throw InnerBoomX;
        }
    }

    public class InnerY : IOutlet<InnerNotification>
    {
        public async Task HandleAsync(InnerNotification notification, CancellationToken cancellationToken)
        {
            await Task.Yield();
            throw InnerBoomY;
        }
    }

    /// <summary>Publishes a notification whose two outlets both fail.</summary>
    public class NestedPublishingOutlet(IConduit conduit) : IOutlet<OrderShipped>
    {
        public Task HandleAsync(OrderShipped notification, CancellationToken cancellationToken)
            => conduit.PublishAsync(new InnerNotification(), cancellationToken);
    }

    public class CancellationObserver1 : IOutlet<OrderShipped>
    {
        public async Task HandleAsync(OrderShipped notification, CancellationToken cancellationToken)
        {
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    public class CancellationObserver2 : IOutlet<OrderShipped>
    {
        public async Task HandleAsync(OrderShipped notification, CancellationToken cancellationToken)
        {
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    public class RecordingManifold(Trace trace) : IManifold
    {
        public async Task DistributeAsync(IReadOnlyList<OutletRun> outlets, CancellationToken cancellationToken)
        {
            foreach (var outlet in outlets)
            {
                trace.OutletTypes.Add(outlet.Outlet.GetType());
                await outlet.RunAsync(cancellationToken);
            }
        }
    }

    private static (IConduit Conduit, Trace Trace) Build(Action<IConduitConfigurationBuilder> configure)
    {
        var services = new ServiceCollection();
        var trace = new Trace();
        services.AddSingleton(trace);
        services.AddSingleton(new Gate());
        services.AddConduit(configure, new Mock<ILog>().Object);
        var root = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        return (root.CreateScope().ServiceProvider.GetRequiredService<IConduit>(), trace);
    }

    [Fact]
    public async Task UseManifold_Should_Replace_The_Default_Manifold()
    {
        // Arrange
        var (conduit, trace) = Build(c => c
            .UseManifold<RecordingManifold>()
            .RegisterOutlet<OrderShipped, A>()
            .RegisterOutlet<OrderShipped, B>());

        // Act
        await conduit.PublishAsync(new OrderShipped());

        // Assert
        Assert.Equal([typeof(A), typeof(B)], trace.OutletTypes);
        Assert.Equal(["A", "B"], trace.Steps);
    }

    [Fact]
    public async Task ConcurrentManifold_Should_Start_Every_Outlet_Before_Awaiting_Any()
    {
        // Arrange: each outlet waits until both have started, so a one-at-a-time run would never finish.
        var (conduit, _) = Build(c => c
            .UseManifold<ConcurrentManifold>()
            .RegisterOutlet<OrderShipped, GateOutlet1>()
            .RegisterOutlet<OrderShipped, GateOutlet2>());

        // Act
        var publish = conduit.PublishAsync(new OrderShipped());
        var finished = await Task.WhenAny(publish, Task.Delay(TimeSpan.FromSeconds(5)));

        // Assert
        Assert.Same(publish, finished);
        await publish;
    }

    [Fact]
    public async Task ConcurrentManifold_Should_Run_Every_Outlet_When_One_Fails()
    {
        // Arrange
        var (conduit, trace) = Build(c => c
            .UseManifold<ConcurrentManifold>()
            .RegisterOutlet<OrderShipped, ThrowingA>()
            .RegisterOutlet<OrderShipped, B>());

        // Act
        var exception = await Assert.ThrowsAsync<OutletFailedException>(() => conduit.PublishAsync(new OrderShipped()));

        // Assert
        Assert.Same(BoomA, exception.InnerException);
        Assert.Equal(["B"], trace.Steps);
    }

    [Fact]
    public async Task ConcurrentManifold_Should_Report_Every_Failure()
    {
        // Arrange
        var (conduit, _) = Build(c => c
            .UseManifold<ConcurrentManifold>()
            .RegisterOutlet<OrderShipped, ThrowingA>()
            .RegisterOutlet<OrderShipped, ThrowingB>());

        // Act
        var exception = await Assert.ThrowsAsync<OutletFailedException>(() => conduit.PublishAsync(new OrderShipped()));

        // Assert
        Assert.Contains("2 outlets failed", exception.Message);
        var aggregate = Assert.IsType<AggregateException>(exception.InnerException);
        Assert.Equal(2, aggregate.InnerExceptions.Count);
        Assert.Contains(BoomA, aggregate.InnerExceptions);
        Assert.Contains(BoomB, aggregate.InnerExceptions);
    }

    [Fact]
    public async Task ConcurrentManifold_Should_Let_Caller_Cancellation_Through_Unwrapped()
    {
        // Arrange
        var (conduit, _) = Build(c => c
            .UseManifold<ConcurrentManifold>()
            .RegisterOutlet<OrderShipped, CancellationObserver1>()
            .RegisterOutlet<OrderShipped, CancellationObserver2>());
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        // Act
        var act = () => conduit.PublishAsync(new OrderShipped(), cancelled.Token);

        // Assert
        var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(act);
        Assert.Equal(cancelled.Token, exception.CancellationToken);
    }

    [Fact]
    public async Task ConcurrentManifold_Should_Pass_A_Conduit_Exception_Through_Among_Several_Failures()
    {
        // Arrange: one outlet's push fails validation while another fails outright.
        var (conduit, _) = Build(c => c
            .UseManifold<ConcurrentManifold>()
            .RegisterOutlet<OrderShipped, ThrowingA>()
            .RegisterOutlet<OrderShipped, InvalidPushOutlet>());

        // Act
        var exception = await Assert.ThrowsAsync<ValidationFailedException>(() => conduit.PublishAsync(new OrderShipped()));

        // Assert: unwrapped, so ASP.NET Core still maps it to 400.
        Assert.Same(Invalid, exception);
    }

    [Fact]
    public async Task ConcurrentManifold_Should_Flatten_A_Nested_Publishs_Failures_Into_One_List()
    {
        // Arrange: one outlet's own publish fails twice over, while another outlet fails.
        var (conduit, _) = Build(c => c
            .UseManifold<ConcurrentManifold>()
            .RegisterOutlet<OrderShipped, NestedPublishingOutlet>()
            .RegisterOutlet<OrderShipped, ThrowingA>()
            .RegisterOutlet<InnerNotification, InnerX>()
            .RegisterOutlet<InnerNotification, InnerY>());

        // Act
        var exception = await Assert.ThrowsAsync<OutletFailedException>(() => conduit.PublishAsync(new OrderShipped()));

        // Assert: one flat list of what the outlets threw, not an AggregateException inside another.
        var aggregate = Assert.IsType<AggregateException>(exception.InnerException);
        // Concurrent outlets finish in no promised order.
        Assert.Equal(3, aggregate.InnerExceptions.Count);
        Assert.Contains(InnerBoomX, aggregate.InnerExceptions);
        Assert.Contains(InnerBoomY, aggregate.InnerExceptions);
        Assert.Contains(BoomA, aggregate.InnerExceptions);
    }
}
