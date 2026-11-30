using conduit.logging;
using conduit.tests.Handlers;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace conduit.tests;

public class ConduitPushTests
{
    private readonly IServiceProvider _provider;
    private readonly Mock<ILog> _loggerMock;

    public ConduitPushTests()
    {
        _loggerMock = new Mock<ILog>();
        var services = new ServiceCollection();
        services.AddConduit(c => c.RegisterHandlersFromAssemblyContaining<ConduitPushTests>(), _loggerMock.Object);
        _provider = services.BuildServiceProvider();
    }
    
    [Fact]
    public async Task PushAsync_Returns_A_Response_From_A_Scanned_Handler()
    {
        // Act
        var conduit = _provider.GetRequiredService<IConduit>();
        var response = await conduit.PushAsync(new TestRequest(), CancellationToken.None);

        // Assert
        response.Should().NotBeNull();
    }
    
    [Fact]
    public async Task PushAsync_Runs_The_Handler_Once()
    {
        // Act
        var conduit = _provider.GetRequiredService<IConduit>();
        await conduit.PushAsync(new TestRequest(), CancellationToken.None);

        // Assert
        _loggerMock.Verify(l => l.Info(It.IsAny<string>()), Times.Once);
    }

    public class TwoResponseRequest : IRequest<TestResponse>, IRequest<string>;

    public class UnregisteredRequest : IRequest<TestResponse>;

    [Fact]
    public async Task PushObjectAsync_Returns_The_Handlers_Response()
    {
        object request = new TestRequest { Message = "hi" };

        var response = await _provider.GetRequiredService<IConduit>().PushObjectAsync(request);

        response.Should().BeOfType<TestResponse>().Which.Value.Should().Be("hi");
    }

    [Fact]
    public async Task PushObjectWithDebugAsync_Returns_The_Response_And_Metrics()
    {
        object request = new TestRequest { Message = "hi" };

        var result = await _provider.GetRequiredService<IConduit>().PushObjectWithDebugAsync(request);

        result.Response.Should().BeOfType<TestResponse>().Which.Value.Should().Be("hi");
        result.Metrics.Should().NotBeEmpty();
    }

    [Fact]
    public async Task PushObject_Throws_ArgumentNullException_For_A_Null_Request()
    {
        var conduit = _provider.GetRequiredService<IConduit>();

        (await Assert.ThrowsAsync<ArgumentNullException>(() => conduit.PushObjectAsync(null!))).ParamName.Should().Be("request");
        (await Assert.ThrowsAsync<ArgumentNullException>(() => conduit.PushObjectWithDebugAsync(null!))).ParamName.Should().Be("request");
    }

    [Fact]
    public void PushObject_Reports_An_Invalid_Request_On_The_Returned_Task_Like_PushAsync()
    {
        var conduit = _provider.GetRequiredService<IConduit>();

        conduit.PushObjectAsync(null!).IsFaulted.Should().BeTrue();
        conduit.PushObjectWithDebugAsync("not a request").IsFaulted.Should().BeTrue();
    }

    [Fact]
    public async Task PushObject_Throws_ArgumentException_For_An_Object_That_Is_Not_A_Request()
    {
        var conduit = _provider.GetRequiredService<IConduit>();

        (await Assert.ThrowsAsync<ArgumentException>(() => conduit.PushObjectAsync("not a request"))).ParamName.Should().Be("request");
        await Assert.ThrowsAsync<ArgumentException>(() => conduit.PushObjectWithDebugAsync("not a request"));
    }

    [Fact]
    public async Task PushObject_Throws_ArgumentException_When_The_Response_Type_Is_Ambiguous()
    {
        var conduit = _provider.GetRequiredService<IConduit>();

        (await Assert.ThrowsAsync<ArgumentException>(() => conduit.PushObjectAsync(new TwoResponseRequest())))
            .Message.Should().Contain(nameof(TwoResponseRequest));
        await Assert.ThrowsAsync<ArgumentException>(() => conduit.PushObjectWithDebugAsync(new TwoResponseRequest()));
    }

    [Fact]
    public async Task PushObject_Throws_PipeNotFoundException_When_No_Pipe_Is_Registered()
    {
        var conduit = _provider.GetRequiredService<IConduit>();

        await Assert.ThrowsAsync<conduit.Exceptions.PipeNotFoundException>(() => conduit.PushObjectAsync(new UnregisteredRequest()));
        await Assert.ThrowsAsync<conduit.Exceptions.PipeNotFoundException>(() => conduit.PushObjectWithDebugAsync(new UnregisteredRequest()));
    }
}
