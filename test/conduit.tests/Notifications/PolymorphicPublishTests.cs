using conduit.logging;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace conduit.tests.Notifications;

public class PolymorphicPublishTests
{
    public interface IAuditable : INotification;

    public class ShipmentEvent : INotification;

    public class OrderShipped : ShipmentEvent, IAuditable;

    public readonly struct Ping : INotification;

    public class Trace
    {
        public List<string> Steps { get; } = [];
    }

    public class ExactOutlet(Trace trace) : IOutlet<OrderShipped>
    {
        public Task HandleAsync(OrderShipped notification, CancellationToken cancellationToken)
        {
            trace.Steps.Add("exact");
            return Task.CompletedTask;
        }
    }

    public class BaseOutlet(Trace trace) : IOutlet<ShipmentEvent>
    {
        public Task HandleAsync(ShipmentEvent notification, CancellationToken cancellationToken)
        {
            trace.Steps.Add("base");
            return Task.CompletedTask;
        }
    }

    public class AuditOutlet(Trace trace) : IOutlet<IAuditable>
    {
        public Task HandleAsync(IAuditable notification, CancellationToken cancellationToken)
        {
            trace.Steps.Add("audit");
            return Task.CompletedTask;
        }
    }

    public class CatchAllOutlet(Trace trace) : IOutlet<INotification>
    {
        public Task HandleAsync(INotification notification, CancellationToken cancellationToken)
        {
            trace.Steps.Add($"catch-all:{notification.GetType().Name}");
            return Task.CompletedTask;
        }
    }

    public class TwoFacedOutlet(Trace trace) : IOutlet<OrderShipped>, IOutlet<INotification>
    {
        public Task HandleAsync(OrderShipped notification, CancellationToken cancellationToken)
        {
            trace.Steps.Add("two-faced:exact");
            return Task.CompletedTask;
        }

        public Task HandleAsync(INotification notification, CancellationToken cancellationToken)
        {
            trace.Steps.Add("two-faced:catch-all");
            return Task.CompletedTask;
        }
    }

    public class Entity;

    public class EntityChanged : Entity, INotification;

    public class EntityRenamed : EntityChanged;

    public class RenamedOutlet(Trace trace) : IOutlet<EntityRenamed>
    {
        public Task HandleAsync(EntityRenamed notification, CancellationToken cancellationToken)
        {
            trace.Steps.Add("renamed");
            return Task.CompletedTask;
        }
    }

    public class ChangedOutlet(Trace trace) : IOutlet<EntityChanged>
    {
        public Task HandleAsync(EntityChanged notification, CancellationToken cancellationToken)
        {
            trace.Steps.Add("changed");
            return Task.CompletedTask;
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
    public async Task PublishAsync_Should_Run_Outlets_For_A_Base_Class()
    {
        // Arrange
        var (conduit, trace) = Build(c => c.RegisterOutlet<ShipmentEvent, BaseOutlet>());

        // Act
        await conduit.PublishAsync(new OrderShipped());

        // Assert
        Assert.Equal(["base"], trace.Steps);
    }

    [Fact]
    public async Task PublishAsync_Should_Run_Outlets_For_An_Interface()
    {
        // Arrange
        var (conduit, trace) = Build(c => c.RegisterOutlet<IAuditable, AuditOutlet>());

        // Act
        await conduit.PublishAsync(new OrderShipped());

        // Assert
        Assert.Equal(["audit"], trace.Steps);
    }

    [Fact]
    public async Task PublishAsync_Should_Run_A_Catch_All_Outlet_For_Every_Notification()
    {
        // Arrange
        var (conduit, trace) = Build(c => c.RegisterOutlet<INotification, CatchAllOutlet>());

        // Act
        await conduit.PublishAsync(new OrderShipped());
        await conduit.PublishAsync(new ShipmentEvent());

        // Assert
        Assert.Equal(["catch-all:OrderShipped", "catch-all:ShipmentEvent"], trace.Steps);
    }

    [Fact]
    public async Task PublishAsync_Should_Run_The_Most_Specific_Outlets_First()
    {
        // Arrange: registered least specific first, to show order comes from the type, not registration.
        var (conduit, trace) = Build(c => c
            .RegisterOutlet<INotification, CatchAllOutlet>()
            .RegisterOutlet<ShipmentEvent, BaseOutlet>()
            .RegisterOutlet<OrderShipped, ExactOutlet>());

        // Act
        await conduit.PublishAsync(new OrderShipped());

        // Assert
        Assert.Equal(["exact", "base", "catch-all:OrderShipped"], trace.Steps);
    }

    [Fact]
    public async Task PublishAsync_Should_Dispatch_On_The_Runtime_Type()
    {
        // Arrange
        var (conduit, trace) = Build(c => c.RegisterOutlet<OrderShipped, ExactOutlet>());
        INotification notification = new OrderShipped();

        // Act
        await conduit.PublishAsync(notification);

        // Assert
        Assert.Equal(["exact"], trace.Steps);
    }

    [Fact]
    public async Task PublishAsync_Should_Run_An_Outlet_Once_Per_Interface_It_Implements()
    {
        // Arrange
        var (conduit, trace) = Build(c => c
            .RegisterOutlet<OrderShipped, TwoFacedOutlet>()
            .RegisterOutlet<INotification, TwoFacedOutlet>());

        // Act
        await conduit.PublishAsync(new OrderShipped());

        // Assert
        Assert.Equal(["two-faced:exact", "two-faced:catch-all"], trace.Steps);
    }

    [Fact]
    public async Task PublishAsync_Should_Deliver_A_Struct_Notification_To_A_Catch_All_Outlet()
    {
        // Arrange
        var (conduit, trace) = Build(c => c.RegisterOutlet<INotification, CatchAllOutlet>());

        // Act
        await conduit.PublishAsync(new Ping());

        // Assert
        Assert.Equal(["catch-all:Ping"], trace.Steps);
    }

    [Fact]
    public async Task PublishAsync_Should_Stop_Walking_Base_Classes_At_One_That_Is_Not_A_Notification()
    {
        // Arrange: EntityRenamed -> EntityChanged (a notification) -> Entity (not one) -> object.
        var (conduit, trace) = Build(c => c
            .RegisterOutlet<EntityRenamed, RenamedOutlet>()
            .RegisterOutlet<EntityChanged, ChangedOutlet>());

        // Act
        await conduit.PublishAsync(new EntityRenamed());

        // Assert
        Assert.Equal(["renamed", "changed"], trace.Steps);
    }
}
