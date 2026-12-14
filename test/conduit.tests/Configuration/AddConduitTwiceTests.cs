using conduit.Exceptions;
using conduit.logging;
using conduit.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace conduit.tests.Configuration;

public class AddConduitTwiceTests
{
    [Fact]
    public void AddConduit_Should_Throw_When_Conduit_Has_Already_Been_Added()
    {
        // Arrange: a second call would re-add the defaults and silently undo the first call's choices.
        var services = new ServiceCollection();
        services.AddConduit(c => c.UseManifold<ConcurrentManifold>(), new Mock<ILog>().Object);

        // Act
        var act = () => services.AddConduit(_ => { }, new Mock<ILog>().Object);

        // Assert
        Assert.Throws<ConduitAlreadyRegisteredException>(act);
    }

    [Fact]
    public void AddConduit_Without_Configuration_Should_Throw_When_Conduit_Has_Already_Been_Added()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddConduit(new Mock<ILog>().Object);

        // Act
        var act = () => services.AddConduit(new Mock<ILog>().Object);

        // Assert
        Assert.Throws<ConduitAlreadyRegisteredException>(act);
    }

    [Fact]
    public void AddConduit_Should_Keep_The_Chosen_Manifold()
    {
        // Act
        var services = new ServiceCollection();
        services.AddConduit(c => c.UseManifold<ConcurrentManifold>(), new Mock<ILog>().Object);

        // Assert
        Assert.IsType<ConcurrentManifold>(services.BuildServiceProvider().GetRequiredService<IManifold>());
    }
}
