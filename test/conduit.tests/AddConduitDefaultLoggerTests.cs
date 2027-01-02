using conduit.logging;
using conduit.tests.Handlers;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace conduit.tests;

public class AddConduitDefaultLoggerTests
{
    [Fact]
    public async Task AddConduit_Without_A_Logger_Should_Use_A_Scoped_ConsoleLog()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddConduit(c => c.RegisterHandlersFromAssemblyContaining<AddConduitDefaultLoggerTests>());
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var scope = provider.CreateScope();

        // Act
        var response = await scope.ServiceProvider.GetRequiredService<IPump>().PushAsync(new TestRequest());

        // Assert
        Assert.NotNull(response);
        Assert.Equal(ServiceLifetime.Scoped, Assert.Single(services, d => d.ServiceType == typeof(ILog)).Lifetime);
        Assert.IsType<ConsoleLog>(scope.ServiceProvider.GetRequiredService<ILog>());
    }
}
