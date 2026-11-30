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
    public async Task PushAsync_With_A_Runtime_Typed_Request_Returns_The_Handlers_Response()
    {
        object request = new TestRequest { Message = "hi" };

        var response = await _provider.GetRequiredService<IConduit>().PushAsync(request);

        response.Should().BeOfType<TestResponse>().Which.Value.Should().Be("hi");
    }

    [Fact]
    public async Task PushWithDebugAsync_With_A_Runtime_Typed_Request_Returns_The_Response_And_Metrics()
    {
        object request = new TestRequest { Message = "hi" };

        var result = await _provider.GetRequiredService<IConduit>().PushWithDebugAsync(request);

        result.Response.Should().BeOfType<TestResponse>().Which.Value.Should().Be("hi");
        result.Metrics.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Runtime_Typed_Push_Throws_ArgumentNullException_For_A_Null_Request()
    {
        var conduit = _provider.GetRequiredService<IConduit>();

        (await Assert.ThrowsAsync<ArgumentNullException>(() => conduit.PushAsync((object)null!))).ParamName.Should().Be("request");
        (await Assert.ThrowsAsync<ArgumentNullException>(() => conduit.PushWithDebugAsync((object)null!))).ParamName.Should().Be("request");
    }

    [Fact]
    public async Task Runtime_Typed_Push_Throws_ArgumentException_For_An_Object_That_Is_Not_A_Request()
    {
        var conduit = _provider.GetRequiredService<IConduit>();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => conduit.PushAsync("not a request"));
        ex.ParamName.Should().Be("request");
        await Assert.ThrowsAsync<ArgumentException>(() => conduit.PushWithDebugAsync("not a request"));
    }

    [Fact]
    public async Task Runtime_Typed_Push_Throws_ArgumentException_When_The_Response_Type_Is_Ambiguous()
    {
        object request = new TwoResponseRequest();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => _provider.GetRequiredService<IConduit>().PushAsync(request));
        ex.Message.Should().Contain(nameof(TwoResponseRequest));
    }

    [Fact]
    public async Task Runtime_Typed_Push_Throws_PipeNotFoundException_When_No_Pipe_Is_Registered()
    {
        object request = new UnregisteredRequest();

        await Assert.ThrowsAsync<conduit.Exceptions.PipeNotFoundException>(() => _provider.GetRequiredService<IConduit>().PushAsync(request));
    }
}
