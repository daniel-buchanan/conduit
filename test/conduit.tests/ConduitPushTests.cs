using conduit.logging;
using conduit.tests.Handlers;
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
        Assert.NotNull(response);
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

        Assert.Equal("hi", Assert.IsType<TestResponse>(response).Value);
    }

    [Fact]
    public async Task PushObjectWithDebugAsync_Returns_The_Response_And_Metrics()
    {
        object request = new TestRequest { Message = "hi" };

        var result = await _provider.GetRequiredService<IConduit>().PushObjectWithDebugAsync(request);

        Assert.Equal("hi", Assert.IsType<TestResponse>(result.Response).Value);
        Assert.NotEmpty(result.Metrics);
    }

    [Fact]
    public async Task PushObject_Throws_ArgumentNullException_For_A_Null_Request()
    {
        var conduit = _provider.GetRequiredService<IConduit>();

        Assert.Equal("request", (await Assert.ThrowsAsync<ArgumentNullException>(() => conduit.PushObjectAsync(null!))).ParamName);
        Assert.Equal("request", (await Assert.ThrowsAsync<ArgumentNullException>(() => conduit.PushObjectWithDebugAsync(null!))).ParamName);
    }

    [Fact]
    public void PushObject_Reports_An_Invalid_Request_On_The_Returned_Task_Like_PushAsync()
    {
        var conduit = _provider.GetRequiredService<IConduit>();

        Assert.True(conduit.PushObjectAsync(null!).IsFaulted);
        Assert.True(conduit.PushObjectWithDebugAsync("not a request").IsFaulted);
    }

    [Fact]
    public async Task PushObject_Throws_ArgumentException_For_An_Object_That_Is_Not_A_Request()
    {
        var conduit = _provider.GetRequiredService<IConduit>();

        Assert.Equal("request", (await Assert.ThrowsAsync<ArgumentException>(() => conduit.PushObjectAsync("not a request"))).ParamName);
        await Assert.ThrowsAsync<ArgumentException>(() => conduit.PushObjectWithDebugAsync("not a request"));
    }

    [Fact]
    public async Task PushObject_Throws_ArgumentException_When_The_Response_Type_Is_Ambiguous()
    {
        var conduit = _provider.GetRequiredService<IConduit>();

        Assert.Contains(nameof(TwoResponseRequest),
            (await Assert.ThrowsAsync<ArgumentException>(() => conduit.PushObjectAsync(new TwoResponseRequest()))).Message);
        await Assert.ThrowsAsync<ArgumentException>(() => conduit.PushObjectWithDebugAsync(new TwoResponseRequest()));
    }

    [Fact]
    public async Task PushObject_Throws_PipeNotFoundException_When_No_Pipe_Is_Registered()
    {
        var conduit = _provider.GetRequiredService<IConduit>();

        await Assert.ThrowsAsync<conduit.Exceptions.PipeNotFoundException>(() => conduit.PushObjectAsync(new UnregisteredRequest()));
        await Assert.ThrowsAsync<conduit.Exceptions.PipeNotFoundException>(() => conduit.PushObjectWithDebugAsync(new UnregisteredRequest()));
    }

    [Fact]
    public async Task PushAsync_Throws_ArgumentNullException_For_A_Null_Request()
    {
        var conduit = _provider.GetRequiredService<IConduit>();

        Assert.Equal("request", (await Assert.ThrowsAsync<ArgumentNullException>(() => conduit.PushAsync<TestResponse>(null!))).ParamName);
        Assert.Equal("request", (await Assert.ThrowsAsync<ArgumentNullException>(() => conduit.PushWithDebugAsync<TestResponse>(null!))).ParamName);
    }
}
