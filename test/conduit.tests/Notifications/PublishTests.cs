using conduit.logging;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace conduit.tests.Notifications;

public class PublishTests
{
    public class OrderShipped : INotification;

    public class Trace
    {
        public List<string> Steps { get; } = [];
        public List<object> Instances { get; } = [];
    }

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
        public Task HandleAsync(OrderShipped notification, CancellationToken cancellationToken)
        {
            trace.Steps.Add("B");
            return Task.CompletedTask;
        }
    }

    public class InstanceRecordingOutlet(Trace trace) : IOutlet<OrderShipped>
    {
        public Task HandleAsync(OrderShipped notification, CancellationToken cancellationToken)
        {
            trace.Instances.Add(this);
            return Task.CompletedTask;
        }
    }

    private static (IServiceProvider Root, Trace Trace, Mock<ILog> Log) Build(Action<IConduitConfigurationBuilder> configure)
    {
        var services = new ServiceCollection();
        var trace = new Trace();
        var log = new Mock<ILog>();
        services.AddSingleton(trace);
        services.AddConduit(configure, log.Object);
        return (services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true }), trace, log);
    }

    private static IConduit ConduitIn(IServiceProvider root)
        => root.CreateScope().ServiceProvider.GetRequiredService<IConduit>();

    [Fact]
    public async Task PublishAsync_Should_Complete_When_No_Outlets_Are_Registered()
    {
        // Arrange
        var (root, trace, _) = Build(_ => { });

        // Act
        await ConduitIn(root).PublishAsync(new OrderShipped());

        // Assert
        Assert.Empty(trace.Steps);
    }

    [Fact]
    public async Task PublishAsync_Should_Run_Every_Outlet_For_The_Notification_In_Registration_Order()
    {
        // Arrange
        var (root, trace, _) = Build(c => c
            .RegisterOutlet<OrderShipped, A>()
            .RegisterOutlet<OrderShipped, B>());

        // Act
        await ConduitIn(root).PublishAsync(new OrderShipped());

        // Assert
        Assert.Equal(["A", "B"], trace.Steps);
    }

    [Fact]
    public async Task PublishAsync_Should_Run_An_Outlet_Registered_Twice_Once()
    {
        // Arrange
        var (root, trace, _) = Build(c => c
            .RegisterOutlet<OrderShipped, A>()
            .RegisterOutlet<OrderShipped, A>());

        // Act
        await ConduitIn(root).PublishAsync(new OrderShipped());

        // Assert
        Assert.Equal(["A"], trace.Steps);
    }

    [Fact]
    public async Task PublishAsync_Should_Resolve_Outlets_From_The_Callers_Scope()
    {
        // Arrange
        var (root, trace, _) = Build(c => c.RegisterOutlet<OrderShipped, InstanceRecordingOutlet>());

        // Act
        await ConduitIn(root).PublishAsync(new OrderShipped());
        await ConduitIn(root).PublishAsync(new OrderShipped());

        // Assert: scoped, so each scope gets its own outlet.
        Assert.Equal(2, trace.Instances.Count);
        Assert.NotSame(trace.Instances[0], trace.Instances[1]);
    }

    [Fact]
    public async Task PublishAsync_Should_Fault_The_Task_For_A_Null_Notification()
    {
        // Arrange
        var (root, _, _) = Build(_ => { });
        var conduit = ConduitIn(root);

        // Act: the call itself must not throw.
        var task = conduit.PublishAsync<OrderShipped>(null!);

        // Assert
        await Assert.ThrowsAsync<ArgumentNullException>(() => task);
    }

    [Fact]
    public async Task PublishObjectAsync_Should_Fault_The_Task_For_An_Object_That_Is_Not_A_Notification()
    {
        // Arrange
        var (root, _, _) = Build(_ => { });
        var conduit = ConduitIn(root);

        // Act
        var task = conduit.PublishObjectAsync(new object());

        // Assert
        await Assert.ThrowsAsync<ArgumentException>(() => task);
    }

    [Fact]
    public async Task PublishObjectAsync_Should_Fault_The_Task_For_A_Null_Notification()
    {
        // Arrange
        var (root, _, _) = Build(_ => { });
        var conduit = ConduitIn(root);

        // Act
        var task = conduit.PublishObjectAsync(null!);

        // Assert
        await Assert.ThrowsAsync<ArgumentNullException>(() => task);
    }

    [Fact]
    public async Task PublishObjectAsync_Should_Run_The_Outlets_For_The_Runtime_Type()
    {
        // Arrange
        var (root, trace, _) = Build(c => c.RegisterOutlet<OrderShipped, A>());

        // Act
        await ConduitIn(root).PublishObjectAsync(new OrderShipped());

        // Assert
        Assert.Equal(["A"], trace.Steps);
    }

    [Fact]
    public async Task PublishAsync_Should_Log_The_Publish_And_Each_Outlet_At_Debug()
    {
        // Arrange
        var (root, _, log) = Build(c => c
            .RegisterOutlet<OrderShipped, A>()
            .RegisterOutlet<OrderShipped, B>());

        // Act
        await ConduitIn(root).PublishAsync(new OrderShipped());

        // Assert
        log.Verify(l => l.Debug(It.Is<string>(m => m.Contains("OrderShipped") && m.Contains("2 outlet"))), Times.Once);
        log.Verify(l => l.Debug(It.Is<string>(m => m.Contains("] A :: Running outlet for OrderShipped"))), Times.Once);
    }
}
