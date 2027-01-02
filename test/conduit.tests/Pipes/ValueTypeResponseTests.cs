using conduit.logging;
using conduit.Pipes;
using conduit.Pipes.Stages;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace conduit.tests.Pipes;

public class ValueTypeResponseTests
{
    public class CountRequest(int count) : IRequest<int>
    {
        public int Count { get; } = count;
    }

    public class CountHandler(ILog logger) : RequestHandler<CountRequest, int>(logger)
    {
        public override Task<int> HandleAsync(CountRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(request.Count);
    }

    public class Seen
    {
        public List<Optional<int>> Responses { get; } = [];
    }

    public class RecordingStage(ILog logger, Seen seen) : ResponseAwarePipeStage<CountRequest, int>(logger)
    {
        protected override Task<StageResult<CountRequest, int>> ExecuteInternalAsync(
            Guid instanceId, CountRequest request, Optional<int> currentResponse, CancellationToken cancellationToken)
        {
            seen.Responses.Add(currentResponse);
            return Task.FromResult(StageResult.WithIndeterminateResult<CountRequest, int>(GetType()));
        }
    }

    public class ZeroStage(ILog logger) : PipeStage<CountRequest, int>(logger)
    {
        protected override Task<StageResult<CountRequest, int>> ExecuteInternalAsync(
            Guid instanceId, CountRequest request, CancellationToken cancellationToken)
            => Task.FromResult(StageResult.WithResult<CountRequest, int>(0, GetType()));
    }

    public class ZeroValve : IValve<CountRequest, int>
    {
        public async Task<Optional<int>> ExecuteAsync(CountRequest request, Downstream<int> downstream, CancellationToken cancellationToken)
        {
            await downstream(cancellationToken);
            return 0;
        }
    }

    public class PassingValve : IValve<CountRequest, int>
    {
        public async Task<Optional<int>> ExecuteAsync(CountRequest request, Downstream<int> downstream, CancellationToken cancellationToken)
            => await downstream(cancellationToken);
    }

    public class ClosedValve : IValve<CountRequest, int>
    {
        public Task<Optional<int>> ExecuteAsync(CountRequest request, Downstream<int> downstream, CancellationToken cancellationToken)
            => Task.FromResult(Optional<int>.None);
    }

    private static (IConduit Conduit, Seen Seen) BuildConduitWithSeen(Action<IConduitConfigurationBuilder> configure)
    {
        var services = new ServiceCollection();
        var seen = new Seen();
        services.AddSingleton(seen);
        services.AddConduit(configure, new Mock<ILog>().Object);
        return (services.BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<IConduit>(), seen);
    }

    private static IConduit BuildConduit(Action<IConduitConfigurationBuilder> configure)
    {
        var services = new ServiceCollection();
        services.AddConduit(configure, new Mock<ILog>().Object);
        return services.BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<IConduit>();
    }

    [Fact]
    public async Task PushAsync_Should_Return_A_Value_Type_Response()
    {
        var conduit = BuildConduit(c => c.RegisterHandler<CountRequest, int, CountHandler>());

        var response = await conduit.PushAsync(new CountRequest(7));

        Assert.Equal(7, response);
    }

    [Fact]
    public async Task PushAsync_Should_Give_A_Stage_Before_The_Handler_No_Response_And_After_It_A_Zero_Response()
    {
        var (conduit, seen) = BuildConduitWithSeen(c => c.RegisterPipe<CountRequest, int>(p =>
        {
            p.AddStage<RecordingStage>();
            p.AddHandler<CountHandler>();
            p.AddStage<RecordingStage>();
        }));

        await conduit.PushAsync(new CountRequest(0));

        Assert.False(seen.Responses[0].HasValue);
        Assert.True(seen.Responses[1].HasValue);
        Assert.Equal(0, seen.Responses[1].Value);
    }

    [Fact]
    public async Task PushAsync_Should_Let_A_Later_Stage_Override_The_Response_With_Zero()
    {
        var (conduit, _) = BuildConduitWithSeen(c => c.RegisterPipe<CountRequest, int>(p =>
        {
            p.AddHandler<CountHandler>();
            p.AddStage<ZeroStage>();
        }));

        var response = await conduit.PushAsync(new CountRequest(5));

        Assert.Equal(0, response);
    }

    [Fact]
    public async Task PushAsync_Should_Let_A_Valve_Replace_The_Response_With_Zero()
    {
        var (conduit, seen) = BuildConduitWithSeen(c => c
            .AddValve(typeof(ZeroValve))
            .RegisterPipe<CountRequest, int>(p =>
            {
                p.AddHandler<CountHandler>();
                p.AddStage<RecordingStage>();
            }));

        var response = await conduit.PushAsync(new CountRequest(5));

        Assert.Equal(0, response);
        var current = Assert.Single(seen.Responses);
        Assert.True(current.HasValue);
        Assert.Equal(0, current.Value);
    }

    [Fact]
    public async Task PushAsync_Should_Keep_An_Earlier_Stages_Response_When_A_Valve_Closes_With_No_Response()
    {
        var (conduit, seen) = BuildConduitWithSeen(c => c
            .AddValve(typeof(ClosedValve))
            .RegisterPipe<CountRequest, int>(p =>
            {
                p.AddStage<ZeroStage>();
                p.AddHandler<CountHandler>();
                p.AddStage<RecordingStage>();
            }));

        await conduit.PushAsync(new CountRequest(5));

        var current = Assert.Single(seen.Responses);
        Assert.True(current.HasValue);
        Assert.Equal(0, current.Value);
    }

    [Fact]
    public async Task PushAsync_Should_Return_Default_When_A_Valve_Closes_And_No_Stage_Produced_A_Response()
    {
        var conduit = BuildConduit(c => c
            .AddValve(typeof(ClosedValve))
            .RegisterHandler<CountRequest, int, CountHandler>());

        var response = await conduit.PushAsync(new CountRequest(5));

        Assert.Equal(0, response);
    }

    [Fact]
    public async Task PushAsync_Should_Pass_A_Zero_Response_Through_A_Valve()
    {
        var (conduit, seen) = BuildConduitWithSeen(c => c
            .AddValve(typeof(PassingValve))
            .RegisterPipe<CountRequest, int>(p =>
            {
                p.AddHandler<CountHandler>();
                p.AddStage<RecordingStage>();
            }));

        var response = await conduit.PushAsync(new CountRequest(0));

        Assert.Equal(0, response);
        var current = Assert.Single(seen.Responses);
        Assert.True(current.HasValue);
        Assert.Equal(0, current.Value);
    }
}
