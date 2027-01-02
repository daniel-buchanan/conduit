using conduit.Exceptions.Handling;
using conduit.logging;
using conduit.tests.Handlers;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace conduit.tests;

public class VoidRequestTests
{
    public class DoThing : IRequest
    {
        public string Name { get; set; } = string.Empty;
    }

    public class DoneThings
    {
        public List<string> Names { get; } = [];
    }

    public class DoThingHandler(ILog logger, DoneThings done) : RequestHandler<DoThing>(logger)
    {
        public override Task HandleAsync(DoThing request, CancellationToken cancellationToken = default)
        {
            done.Names.Add(request.Name);
            return Task.CompletedTask;
        }
    }

    private static (IConduit Conduit, DoneThings Done) Build(Action<IConduitConfigurationBuilder> configure)
    {
        var services = new ServiceCollection();
        var done = new DoneThings();
        services.AddSingleton(done);
        services.AddConduit(configure, new Mock<ILog>().Object);
        return (services.BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<IConduit>(), done);
    }

    [Fact]
    public async Task PushAsync_Runs_A_Scanned_Void_Handler_And_Returns_Unit()
    {
        var (conduit, done) = Build(c => c.RegisterHandlersFromAssemblyContaining<VoidRequestTests>());

        var result = await conduit.PushAsync(new DoThing { Name = "a" });

        Assert.Equal(new[] { "a" }, done.Names);
        Assert.Equal(Unit.Value, result);
    }

    [Fact]
    public async Task PushAsync_Runs_An_Explicitly_Registered_Void_Handler()
    {
        var (conduit, done) = Build(c => c.RegisterHandler<DoThing, Unit, DoThingHandler>());

        await conduit.PushAsync(new DoThing { Name = "b" });

        Assert.Equal(new[] { "b" }, done.Names);
    }

    [Fact]
    public async Task PushObjectAsync_Runs_A_Void_Handler_And_Returns_Unit()
    {
        var (conduit, done) = Build(c => c.RegisterHandlersFromAssemblyContaining<VoidRequestTests>());

        var result = await conduit.PushObjectAsync(new DoThing { Name = "c" });

        Assert.Equal(new[] { "c" }, done.Names);
        Assert.Equal(Unit.Value, result);
    }

    [Fact]
    public void Default_Unit_Is_Unit_Value()
    {
        // A struct Unit can never be missing: its default is the one value (ADR-0031).
        Assert.Equal(default(Unit), Unit.Value);
    }

    [Fact]
    public void Typed_And_Void_Requests_Share_IBaseRequest()
    {
        Assert.IsAssignableFrom<IBaseRequest>(new DoThing());
        Assert.IsAssignableFrom<IBaseRequest>(new TestRequest());
    }

    public class ThrowThing : IRequest;

    public class ThrowThingHandler(ILog logger) : RequestHandler<ThrowThing>(logger)
    {
        public override Task HandleAsync(ThrowThing request, CancellationToken cancellationToken = default)
            => throw new TimeoutException();
    }

    public class TimeoutFallback : IRequestExceptionHandler<ThrowThing, Unit, TimeoutException>
    {
        public int Order => 0;

        public Task HandleAsync(ThrowThing request, TimeoutException exception, ExceptionHandlerState<Unit> state, CancellationToken cancellationToken)
        {
            state.SetHandled(Unit.Value);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task PushWithDebugAsync_Runs_A_Void_Handler_Registered_With_RegisterPipe()
    {
        var (conduit, done) = Build(c => c.RegisterPipe<DoThing, Unit>(p => p.AddHandler<DoThingHandler>()));

        var result = await conduit.PushWithDebugAsync(new DoThing { Name = "d" });

        Assert.Equal(new[] { "d" }, done.Names);
        Assert.Equal(Unit.Value, result.Response);
    }

    [Fact]
    public async Task A_Request_Exception_Handler_Can_Handle_A_Void_Handlers_Exception()
    {
        var services = new ServiceCollection();
        services.AddConduit(c => c.RegisterPipe<ThrowThing, Unit>(p => p.AddHandler<ThrowThingHandler>()), new Mock<ILog>().Object);
        services.AddTransient<IRequestExceptionHandler<ThrowThing, Unit, TimeoutException>, TimeoutFallback>();
        var conduit = services.BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<IConduit>();

        var result = await conduit.PushAsync(new ThrowThing());

        Assert.Equal(Unit.Value, result);
    }

    public class LegacyThing : IRequest<Unit>
    {
        public string Name { get; set; } = string.Empty;
    }

    public class LegacyThingHandler(ILog logger, DoneThings done) : RequestHandler<LegacyThing>(logger)
    {
        public override Task HandleAsync(LegacyThing request, CancellationToken cancellationToken = default)
        {
            done.Names.Add(request.Name);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task A_Plain_Task_Handler_Accepts_A_Request_Declared_As_IRequest_Of_Unit()
    {
        var (conduit, done) = Build(c => c.RegisterHandlersFromAssemblyContaining<VoidRequestTests>());

        await conduit.PushAsync(new LegacyThing { Name = "e" });

        Assert.Equal(new[] { "e" }, done.Names);
    }

    [Fact]
    public async Task A_Void_Handler_Called_Directly_Through_IRequestHandler_Returns_Unit()
    {
        // Arrange: code outside a pipe, such as a test or a decorator, may call the handler by its interface.
        var done = new DoneThings();
        IRequestHandler<DoThing, Unit> handler = new DoThingHandler(new Mock<ILog>().Object, done);

        // Act
        var result = await handler.HandleAsync(new DoThing { Name = "direct" }, CancellationToken.None);

        // Assert
        Assert.Equal(Unit.Value, result);
        Assert.Equal(new[] { "direct" }, done.Names);
    }
}
