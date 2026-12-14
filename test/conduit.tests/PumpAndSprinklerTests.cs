using conduit.logging;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace conduit.tests;

/// <summary>
/// IPump and ISprinkler let a consumer depend on only the half of IConduit it uses (ADR-0029).
/// </summary>
public class PumpAndSprinklerTests
{
    public class Ping : IRequest<Pong>;

    public class Pong
    {
        public string Reply { get; init; } = "";
    }

    public class PingHandler(ILog logger) : RequestHandler<Ping, Pong>(logger)
    {
        public override Task<Pong> HandleAsync(Ping request, CancellationToken cancellationToken = default)
            => Task.FromResult(new Pong { Reply = "pong" });
    }

    public class Rang : INotification;

    public class Bell
    {
        public int Rings { get; set; }
    }

    public class RangOutlet(Bell bell) : IOutlet<Rang>
    {
        public Task HandleAsync(Rang notification, CancellationToken cancellationToken)
        {
            bell.Rings++;
            return Task.CompletedTask;
        }
    }

    private static ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        services.AddScoped<Bell>();
        services.AddConduit(c => c
                .RegisterHandler<Ping, Pong, PingHandler>()
                .RegisterOutlet<Rang, RangOutlet>(),
            new Mock<ILog>().Object);
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    [Fact]
    public async Task A_Pump_Should_Push_A_Request()
    {
        // Arrange
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var pump = scope.ServiceProvider.GetRequiredService<IPump>();

        // Act
        var response = await pump.PushAsync(new Ping());

        // Assert
        Assert.Equal("pong", response!.Reply);
    }

    [Fact]
    public async Task A_Sprinkler_Should_Publish_A_Notification()
    {
        // Arrange
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var sprinkler = scope.ServiceProvider.GetRequiredService<ISprinkler>();

        // Act
        await sprinkler.PublishAsync(new Rang());

        // Assert
        Assert.Equal(1, scope.ServiceProvider.GetRequiredService<Bell>().Rings);
    }

    [Fact]
    public void A_Conduit_Should_Be_Both_A_Pump_And_A_Sprinkler()
    {
        // An existing IConduit dependency can be passed to code that needs only one half.
        Assert.True(typeof(IPump).IsAssignableFrom(typeof(IConduit)));
        Assert.True(typeof(ISprinkler).IsAssignableFrom(typeof(IConduit)));
    }
}
