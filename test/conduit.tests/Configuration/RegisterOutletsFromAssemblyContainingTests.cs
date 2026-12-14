using conduit.logging;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace conduit.tests.Configuration;

// These tests check what the scan registered, rather than publishing: the test assembly holds catch-all outlets from
// other test classes whose dependencies only those classes register, and publishing would resolve them too.
public class RegisterOutletsFromAssemblyContainingTests
{
    public class ScannedNotification : INotification;

    public class ScannedOutlet : IOutlet<ScannedNotification>
    {
        public Task HandleAsync(ScannedNotification notification, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private static ServiceCollection Scan(Action<IConduitConfigurationBuilder>? alsoConfigure = null)
    {
        var services = new ServiceCollection();
        services.AddConduit(c =>
        {
            c.RegisterOutletsFromAssemblyContaining<RegisterOutletsFromAssemblyContainingTests>();
            alsoConfigure?.Invoke(c);
        }, new Mock<ILog>().Object);
        return services;
    }

    [Fact]
    public void Scanned_Outlets_Are_Registered_And_Resolvable()
    {
        // Arrange
        var provider = Scan().BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        // Act
        var outlets = provider.CreateScope().ServiceProvider.GetServices<IOutlet<ScannedNotification>>();

        // Assert
        Assert.IsType<ScannedOutlet>(Assert.Single(outlets));
    }

    [Fact]
    public void Scanned_Outlets_Are_Registered_As_Scoped()
    {
        // Act
        var services = Scan();

        // Assert
        var descriptor = Assert.Single(services, d => d.ServiceType == typeof(IOutlet<ScannedNotification>));
        Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
    }

    [Fact]
    public void Scanning_And_Registering_By_Hand_Registers_An_Outlet_Once()
    {
        // Act
        var services = Scan(c => c.RegisterOutlet<ScannedNotification, ScannedOutlet>());

        // Assert
        Assert.Single(services, d => d.ServiceType == typeof(IOutlet<ScannedNotification>));
    }
}
