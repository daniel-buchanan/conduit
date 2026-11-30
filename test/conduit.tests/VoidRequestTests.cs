using conduit.Exceptions.Handling;
using conduit.logging;
using conduit.tests.Handlers;
using FluentAssertions;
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

        done.Names.Should().Equal("a");
        result.Should().BeSameAs(Unit.Value);
    }

    [Fact]
    public async Task PushAsync_Runs_An_Explicitly_Registered_Void_Handler()
    {
        var (conduit, done) = Build(c => c.RegisterHandler<DoThing, Unit, DoThingHandler>());

        await conduit.PushAsync(new DoThing { Name = "b" });

        done.Names.Should().Equal("b");
    }

    [Fact]
    public async Task PushObjectAsync_Runs_A_Void_Handler_And_Returns_Unit()
    {
        var (conduit, done) = Build(c => c.RegisterHandlersFromAssemblyContaining<VoidRequestTests>());

        var result = await conduit.PushObjectAsync(new DoThing { Name = "c" });

        done.Names.Should().Equal("c");
        result.Should().BeSameAs(Unit.Value);
    }

    [Fact]
    public void Typed_And_Void_Requests_Share_IBaseRequest()
    {
        new DoThing().Should().BeAssignableTo<IBaseRequest>();
        new TestRequest().Should().BeAssignableTo<IBaseRequest>();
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

        done.Names.Should().Equal("d");
        result.Response.Should().BeSameAs(Unit.Value);
    }

    [Fact]
    public async Task A_Request_Exception_Handler_Can_Handle_A_Void_Handlers_Exception()
    {
        var services = new ServiceCollection();
        services.AddConduit(c => c.RegisterPipe<ThrowThing, Unit>(p => p.AddHandler<ThrowThingHandler>()), new Mock<ILog>().Object);
        services.AddTransient<IRequestExceptionHandler<ThrowThing, Unit, TimeoutException>, TimeoutFallback>();
        var conduit = services.BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<IConduit>();

        var result = await conduit.PushAsync(new ThrowThing());

        result.Should().BeSameAs(Unit.Value);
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

        done.Names.Should().Equal("e");
    }
}
