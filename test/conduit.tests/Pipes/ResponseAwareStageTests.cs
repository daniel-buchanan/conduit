using conduit.logging;
using conduit.Pipes;
using conduit.Pipes.Stages;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace conduit.tests.Pipes;

public class ResponseAwareStageTests
{
    public class AuditRequest : IRequest<AuditResponse>;

    public class AuditResponse
    {
        public string Value { get; set; } = string.Empty;
    }

    public class ResponseRecorder
    {
        public List<AuditResponse?> Seen { get; } = [];
    }

    public class AuditRequestHandler(ILog logger) : RequestHandler<AuditRequest, AuditResponse>(logger)
    {
        public override Task<AuditResponse> HandleAsync(AuditRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(new AuditResponse { Value = "handled" });
    }

    public class RecordingStage(ILog logger, ResponseRecorder recorder) : ResponseAwarePipeStage<AuditRequest, AuditResponse>(logger)
    {
        protected override Task<StageResult<AuditRequest, AuditResponse>> ExecuteInternalAsync(
            Guid instanceId, AuditRequest request, Optional<AuditResponse> currentResponse, CancellationToken cancellationToken)
        {
            recorder.Seen.Add(currentResponse.HasValue ? currentResponse.Value : null);
            return Task.FromResult(StageResult.WithIndeterminateResult<AuditRequest, AuditResponse>(GetType()));
        }
    }

    public class OverridingStage(ILog logger) : PipeStage<AuditRequest, AuditResponse>(logger)
    {
        protected override Task<StageResult<AuditRequest, AuditResponse>> ExecuteInternalAsync(
            Guid instanceId, AuditRequest request, CancellationToken cancellationToken)
            => Task.FromResult(StageResult.WithResult<AuditRequest, AuditResponse>(new AuditResponse { Value = "overridden" }, GetType()));
    }

    private static (IPipe<AuditRequest, AuditResponse> Pipe, ResponseRecorder Recorder) BuildPipe(
        Action<IConduitPipeBuilder<AuditRequest, AuditResponse>> configure)
    {
        var services = new ServiceCollection();
        var recorder = new ResponseRecorder();
        services.AddSingleton(recorder);
        services.AddConduit(c => c.RegisterPipe(configure), new Mock<ILog>().Object);
        var provider = services.BuildServiceProvider();
        return (provider.GetRequiredService<IPipe<AuditRequest, AuditResponse>>(), recorder);
    }

    [Fact]
    public async Task PushAsync_Should_Give_A_Stage_After_The_Handler_The_Handlers_Response()
    {
        // Arrange
        var (pipe, recorder) = BuildPipe(p =>
        {
            p.AddHandler<AuditRequestHandler>();
            p.AddStage<RecordingStage>();
        });

        // Act
        await pipe.PushAsync(new AuditRequest());

        // Assert
        Assert.Equal("handled", Assert.Single(recorder.Seen)!.Value);
    }

    [Fact]
    public async Task PushAsync_Should_Give_A_Stage_Before_The_Handler_No_Response()
    {
        // Arrange
        var (pipe, recorder) = BuildPipe(p =>
        {
            p.AddStage<RecordingStage>();
            p.AddHandler<AuditRequestHandler>();
        });

        // Act
        await pipe.PushAsync(new AuditRequest());

        // Assert
        Assert.Null(Assert.Single(recorder.Seen));
    }

    [Fact]
    public async Task PushAsync_Should_Give_A_Stage_The_Response_Of_The_Latest_Stage_That_Overrode_It()
    {
        // Arrange: per ADR-0005 a later stage may replace the handler's response; a stage after that sees the replacement.
        var (pipe, recorder) = BuildPipe(p =>
        {
            p.AddHandler<AuditRequestHandler>();
            p.AddStage<OverridingStage>();
            p.AddStage<RecordingStage>();
        });

        // Act
        await pipe.PushAsync(new AuditRequest());

        // Assert
        Assert.Equal("overridden", Assert.Single(recorder.Seen)!.Value);
    }
}
