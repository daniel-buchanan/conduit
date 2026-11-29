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

    public class CommandRequest : IRequest<TestResponse>, ICommand;

    public class CommandRequestHandler(ILog logger) : RequestHandler<CommandRequest, TestResponse>(logger)
    {
        public override Task<TestResponse> HandleAsync(CommandRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(new TestResponse { Value = "handled" });
    }

    public class CommandOnlyStage<TRequest, TResponse>(ILog logger) : PipeStage<TRequest, TResponse>(logger)
        where TRequest : class, IRequest<TResponse>, ICommand
        where TResponse : class
    {
        protected override Task<StageResult<TRequest, TResponse>> ExecuteInternalAsync(
            Guid instanceId, TRequest request, CancellationToken cancellationToken)
            => Task.FromResult(StageResult.WithIndeterminateResult<TRequest, TResponse>(GetType()));
    }

    private static IServiceProvider BuildWithHandlers()
    {
        var services = new ServiceCollection();
        services.AddConduit(c =>
        {
            c.AddDescriptor(new ServiceDescriptor(typeof(CommandOnlyStage<,>), typeof(CommandOnlyStage<,>), ServiceLifetime.Transient));
            c.AddDefaultPreExecutionStage(typeof(CommandOnlyStage<,>));
            c.RegisterHandler<TestRequest, TestResponse, TestRequestHandler>();
            c.RegisterHandler<CommandRequest, TestResponse, CommandRequestHandler>();
        }, new Mock<ILog>().Object);
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task RegisterHandler_Should_Skip_A_Constrained_Default_Stage_For_A_Request_That_Does_Not_Satisfy_It()
    {
        var provider = BuildWithHandlers();

        var result = await provider.GetRequiredService<IConduit>()
            .PushWithDebugAsync(new TestRequest { Message = "hi" });

        Assert.Equal("hi", result.Response!.Value);
        Assert.DoesNotContain(result.Metrics, m => m.Name.Contains("CommandOnlyStage"));
    }

    [Fact]
    public async Task RegisterHandler_Should_Run_A_Constrained_Default_Stage_For_A_Request_That_Satisfies_It()
    {
        var provider = BuildWithHandlers();

        var result = await provider.GetRequiredService<IConduit>().PushWithDebugAsync(new CommandRequest());

        Assert.Equal("handled", result.Response!.Value);
        Assert.Contains(result.Metrics, m => m.Name.Contains("CommandOnlyStage"));
    }

    public class PipeStageForTest(ILog logger) : PipeStage<TestRequest, TestResponse>(logger)
    {
        protected override Task<StageResult<TestRequest, TestResponse>> ExecuteInternalAsync(
            Guid instanceId, TestRequest request, CancellationToken cancellationToken)
            => Task.FromResult(StageResult.WithResult<TestRequest, TestResponse>(new TestResponse { Value = "piped" }, GetType()));
    }

    public class CommandPipeStage(ILog logger) : PipeStage<CommandRequest, TestResponse>(logger)
    {
        protected override Task<StageResult<CommandRequest, TestResponse>> ExecuteInternalAsync(
            Guid instanceId, CommandRequest request, CancellationToken cancellationToken)
            => Task.FromResult(StageResult.WithResult<CommandRequest, TestResponse>(new TestResponse { Value = "piped" }, GetType()));
    }

    private static IServiceProvider BuildWithPipes()
    {
        var services = new ServiceCollection();
        services.AddConduit(c =>
        {
            c.AddDescriptor(new ServiceDescriptor(typeof(CommandOnlyStage<,>), typeof(CommandOnlyStage<,>), ServiceLifetime.Transient));
            c.AddDefaultPreExecutionStage(typeof(CommandOnlyStage<,>));
            c.RegisterPipe<TestRequest, TestResponse>(p => p.AddStage<PipeStageForTest>());
            c.RegisterPipe<CommandRequest, TestResponse>(p => p.AddStage<CommandPipeStage>());
        }, new Mock<ILog>().Object);
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task RegisterPipe_Should_Skip_A_Constrained_Default_Stage_For_A_Request_That_Does_Not_Satisfy_It()
    {
        var provider = BuildWithPipes();

        var result = await provider.GetRequiredService<IConduit>().PushWithDebugAsync(new TestRequest());

        Assert.Equal("piped", result.Response!.Value);
        Assert.DoesNotContain(result.Metrics, m => m.Name.Contains("CommandOnlyStage"));
    }

    [Fact]
    public async Task RegisterPipe_Should_Run_A_Constrained_Default_Stage_For_A_Request_That_Satisfies_It()
    {
        var provider = BuildWithPipes();

        var result = await provider.GetRequiredService<IConduit>().PushWithDebugAsync(new CommandRequest());

        Assert.Equal("piped", result.Response!.Value);
        Assert.Contains(result.Metrics, m => m.Name.Contains("CommandOnlyStage"));
    }
}
