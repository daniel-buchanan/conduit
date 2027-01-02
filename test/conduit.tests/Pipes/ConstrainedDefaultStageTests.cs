using conduit.logging;
using conduit.Pipes;
using conduit.Pipes.Stages;
using conduit.tests.Handlers;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace conduit.tests.Pipes;

public class ConstrainedDefaultStageTests
{
    public interface ICommand;

    public interface ICommandHandler;

    public interface IAudited;

    public class CommandRequest : IRequest<TestResponse>, ICommand;

    public class CommandRequestHandler(ILog logger) : RequestHandler<CommandRequest, TestResponse>(logger), ICommandHandler
    {
        public override Task<TestResponse> HandleAsync(CommandRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(new TestResponse { Value = "handled" });
    }

    public class AuditedResponse : IAudited;

    public class AuditedRequest : IRequest<AuditedResponse>;

    public class AuditedRequestHandler(ILog logger) : RequestHandler<AuditedRequest, AuditedResponse>(logger)
    {
        public override Task<AuditedResponse> HandleAsync(AuditedRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(new AuditedResponse());
    }

    public abstract class MarkerStage<TRequest, TResponse>(ILog logger) : PipeStage<TRequest, TResponse>(logger)
        where TRequest : class, IRequest<TResponse>
        where TResponse : class
    {
        protected override Task<StageResult<TRequest, TResponse>> ExecuteInternalAsync(
            Guid instanceId, TRequest request, CancellationToken cancellationToken)
            => Task.FromResult(StageResult.WithIndeterminateResult<TRequest, TResponse>(GetType()));
    }

    public class CommandOnlyStage<TRequest, TResponse>(ILog logger) : MarkerStage<TRequest, TResponse>(logger)
        where TRequest : class, IRequest<TResponse>, ICommand
        where TResponse : class;

    public class AuditedResponseOnlyStage<TRequest, TResponse>(ILog logger) : MarkerStage<TRequest, TResponse>(logger)
        where TRequest : class, IRequest<TResponse>
        where TResponse : class, IAudited;

    public class CommandHandlerOnlyStage<TRequest, TResponse, THandler>(ILog logger) : MarkerStage<TRequest, TResponse>(logger)
        where TRequest : class, IRequest<TResponse>
        where TResponse : class
        where THandler : ICommandHandler;

    public class HandlerInterfaceConstrainedStage<TRequest, TResponse, THandler>(ILog logger) : MarkerStage<TRequest, TResponse>(logger)
        where TRequest : class, IRequest<TResponse>
        where TResponse : class
        where THandler : IRequestHandler<TRequest, TResponse>;

    public class HandlerAwareStage<TRequest, TResponse, THandler>(ILog logger) : MarkerStage<TRequest, TResponse>(logger)
        where TRequest : class, IRequest<TResponse>
        where TResponse : class;

    public class OneParameterStage<T>;

    public class ReferenceResponseOnlyStage<TRequest, TResponse>(ILog logger) : MarkerStage<TRequest, TResponse>(logger)
        where TRequest : class, IRequest<TResponse>
        where TResponse : class;

    public class RenamedReferenceResponseOnlyStage<TIn, TOut>(ILog logger) : MarkerStage<TIn, TOut>(logger)
        where TIn : class, IRequest<TOut>
        where TOut : class;

    public class ReferenceResponseOnlyValve<TRequest, TResponse> : IValve<TRequest, TResponse>
        where TRequest : class, IRequest<TResponse>
        where TResponse : class
    {
        public Task<Optional<TResponse>> ExecuteAsync(TRequest request, Downstream<TResponse> downstream, CancellationToken cancellationToken)
            => downstream();
    }

    public class CountRequest : IRequest<int>;

    public class CountRequestHandler(ILog logger) : RequestHandler<CountRequest, int>(logger)
    {
        public override Task<int> HandleAsync(CountRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(1);
    }

    /// <summary>Explicit stage for a RegisterPipe pipe; returns "piped" so the test can tell the pipe ran.</summary>
    public class PipedStage<TRequest>(ILog logger) : PipeStage<TRequest, TestResponse>(logger)
        where TRequest : class, IRequest<TestResponse>
    {
        protected override Task<StageResult<TRequest, TestResponse>> ExecuteInternalAsync(
            Guid instanceId, TRequest request, CancellationToken cancellationToken)
            => Task.FromResult(StageResult.WithResult<TRequest, TestResponse>(new TestResponse { Value = "piped" }, GetType()));
    }

    /// <summary>
    /// Registers <paramref name="defaultStage"/> as a default pre-execution stage (and as an open generic in DI,
    /// which AddDefaultPreExecutionStage leaves to the caller), then applies <paramref name="register"/>.
    /// </summary>
    private static IConduit Build(Type defaultStage, Action<IConduitConfigurationBuilder> register)
    {
        var services = new ServiceCollection();
        services.AddConduit(c =>
        {
            c.AddDescriptor(new ServiceDescriptor(defaultStage, defaultStage, ServiceLifetime.Transient));
            c.AddDefaultPreExecutionStage(defaultStage);
            register(c);
        }, new Mock<ILog>().Object);
        return services.BuildServiceProvider().GetRequiredService<IConduit>();
    }

    private static IConduit BuildWithHandlers(Type defaultStage) => Build(defaultStage, c =>
    {
        c.RegisterHandler<TestRequest, TestResponse, TestRequestHandler>();
        c.RegisterHandler<CommandRequest, TestResponse, CommandRequestHandler>();
        c.RegisterHandler<AuditedRequest, AuditedResponse, AuditedRequestHandler>();
    });

    private static IConduit BuildWithPipes(Type defaultStage) => Build(defaultStage, c =>
    {
        c.RegisterPipe<TestRequest, TestResponse>(p => p.AddStage<PipedStage<TestRequest>>());
        c.RegisterPipe<CommandRequest, TestResponse>(p => p.AddStage<PipedStage<CommandRequest>>());
    });

    private static bool Ran<TResponse>(DebugResult<TResponse> result, string stageName)
        => result.Metrics.Any(m => m.Name.Contains(stageName));

    [Fact]
    public async Task RegisterHandler_Should_Skip_A_Constrained_Default_Stage_For_A_Request_That_Does_Not_Satisfy_It()
    {
        var result = await BuildWithHandlers(typeof(CommandOnlyStage<,>)).PushWithDebugAsync(new TestRequest { Message = "hi" });

        Assert.Equal("hi", result.Response!.Value);
        Assert.False(Ran(result, "CommandOnlyStage"));
    }

    [Fact]
    public async Task RegisterHandler_Should_Run_A_Constrained_Default_Stage_For_A_Request_That_Satisfies_It()
    {
        var result = await BuildWithHandlers(typeof(CommandOnlyStage<,>)).PushWithDebugAsync(new CommandRequest());

        Assert.Equal("handled", result.Response!.Value);
        Assert.True(Ran(result, "CommandOnlyStage"));
    }

    [Fact]
    public async Task RegisterPipe_Should_Skip_A_Constrained_Default_Stage_For_A_Request_That_Does_Not_Satisfy_It()
    {
        var result = await BuildWithPipes(typeof(CommandOnlyStage<,>)).PushWithDebugAsync(new TestRequest());

        Assert.Equal("piped", result.Response!.Value);
        Assert.False(Ran(result, "CommandOnlyStage"));
    }

    [Fact]
    public async Task RegisterPipe_Should_Run_A_Constrained_Default_Stage_For_A_Request_That_Satisfies_It()
    {
        var result = await BuildWithPipes(typeof(CommandOnlyStage<,>)).PushWithDebugAsync(new CommandRequest());

        Assert.Equal("piped", result.Response!.Value);
        Assert.True(Ran(result, "CommandOnlyStage"));
    }

    [Fact]
    public async Task A_Response_Constrained_Default_Stage_Should_Run_Only_For_Responses_That_Satisfy_It()
    {
        var conduit = BuildWithHandlers(typeof(AuditedResponseOnlyStage<,>));

        Assert.False(Ran(await conduit.PushWithDebugAsync(new TestRequest()), "AuditedResponseOnlyStage"));
        Assert.True(Ran(await conduit.PushWithDebugAsync(new AuditedRequest()), "AuditedResponseOnlyStage"));
    }

    [Fact]
    public async Task A_Handler_Constrained_Default_Stage_Should_Be_Checked_Against_The_Handler_Interface_Not_The_Concrete_Handler()
    {
        // RegisterHandler pipes close THandler over IRequestHandler<TRequest,TResponse> (DefaultPipe's
        // DefaultPipeConfiguration), so a constraint naming the concrete handler's own marker never matches,
        // while one the interface satisfies always does.
        var markerConstrained = BuildWithHandlers(typeof(CommandHandlerOnlyStage<,,>));
        var interfaceConstrained = BuildWithHandlers(typeof(HandlerInterfaceConstrainedStage<,,>));

        Assert.False(Ran(await markerConstrained.PushWithDebugAsync(new CommandRequest()), "CommandHandlerOnlyStage"));
        Assert.True(Ran(await interfaceConstrained.PushWithDebugAsync(new CommandRequest()), "HandlerInterfaceConstrainedStage"));
    }

    [Fact]
    public async Task RegisterPipe_Should_Fail_Loudly_For_A_Three_Parameter_Default_Stage_Because_A_Pipe_Has_No_Handler_Type()
    {
        var conduit = BuildWithPipes(typeof(HandlerAwareStage<,,>));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => conduit.PushAsync(new TestRequest()));
        Assert.Contains("HandlerAwareStage", ex.Message);
    }

    [Fact]
    public async Task RegisterHandler_Should_Fail_Loudly_For_A_Default_Stage_That_Does_Not_Take_Two_Or_Three_Type_Parameters()
    {
        var conduit = BuildWithHandlers(typeof(OneParameterStage<>));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => conduit.PushAsync(new TestRequest()));
        Assert.Contains("OneParameterStage", ex.Message);
    }

    [Fact]
    public async Task RegisterHandler_Should_Fail_Loudly_For_A_Default_Stage_Constrained_To_Reference_Responses_On_A_Value_Type_Pipe()
    {
        // Before ADR-0031 every open generic stage had to declare where TResponse : class. Skipping such a stage
        // on a value-type pipe would silently drop it (an authorization stage, say), so the pipe build fails instead.
        var conduit = Build(typeof(ReferenceResponseOnlyStage<,>), c => c.RegisterHandler<CountRequest, int, CountRequestHandler>());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => conduit.PushAsync(new CountRequest()));
        Assert.Contains("ReferenceResponseOnlyStage", ex.Message);
        Assert.Contains("where TResponse : class", ex.Message);
    }

    [Fact]
    public async Task RegisterPipe_Should_Fail_Loudly_For_A_Default_Stage_Constrained_To_Reference_Responses_On_A_Value_Type_Pipe()
    {
        var conduit = Build(typeof(ReferenceResponseOnlyStage<,>), c => c.RegisterPipe<CountRequest, int>(p => p.AddHandler<CountRequestHandler>()));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => conduit.PushAsync(new CountRequest()));
        Assert.Contains("ReferenceResponseOnlyStage", ex.Message);
    }

    [Fact]
    public async Task A_Global_Valve_Constrained_To_Reference_Responses_Should_Fail_Loudly_On_A_Value_Type_Pipe()
    {
        var services = new ServiceCollection();
        services.AddConduit(c => c
            .AddValve(typeof(ReferenceResponseOnlyValve<,>))
            .RegisterHandler<CountRequest, int, CountRequestHandler>(), new Mock<ILog>().Object);
        var conduit = services.BuildServiceProvider().GetRequiredService<IConduit>();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => conduit.PushAsync(new CountRequest()));
        Assert.Contains("ReferenceResponseOnlyValve", ex.Message);
    }

    [Fact]
    public async Task A_Global_Valve_Constrained_To_Reference_Responses_Should_Still_Wrap_A_Reference_Type_Pipe()
    {
        var services = new ServiceCollection();
        services.AddConduit(c => c
            .AddValve(typeof(ReferenceResponseOnlyValve<,>))
            .RegisterHandler<TestRequest, TestResponse, TestRequestHandler>(), new Mock<ILog>().Object);
        var conduit = services.BuildServiceProvider().GetRequiredService<IConduit>();

        var response = await conduit.PushAsync(new TestRequest { Message = "hi" });

        Assert.Equal("hi", response!.Value);
    }

    [Fact]
    public async Task The_Reference_Response_Failure_Should_Name_The_Stages_Own_Type_Parameter()
    {
        var conduit = Build(typeof(RenamedReferenceResponseOnlyStage<,>), c => c.RegisterHandler<CountRequest, int, CountRequestHandler>());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => conduit.PushAsync(new CountRequest()));
        Assert.Contains("where TOut : class", ex.Message);
    }
}
