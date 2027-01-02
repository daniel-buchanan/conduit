using conduit.Exceptions;
using conduit.Exceptions.Handling;
using conduit.logging;
using conduit.Pipes;
using conduit.Pipes.Stages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using Xunit;

namespace conduit.tests.Pipes;

public class PipeEdgeCaseTests
{
    public class EdgeRequest : IRequest<EdgeResponse>;

    public class EdgeResponse
    {
        public string Value { get; init; } = "";
    }

    public class EdgeHandler(ILog logger) : RequestHandler<EdgeRequest, EdgeResponse>(logger)
    {
        public override Task<EdgeResponse> HandleAsync(EdgeRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(new EdgeResponse { Value = "handled" });
    }

    // Its own request type: the test project's assembly scans reject two handlers for one request type.
    public class FailingRequest : IRequest<EdgeResponse>;

    public class FailingHandler(ILog logger) : RequestHandler<FailingRequest, EdgeResponse>(logger)
    {
        public override Task<EdgeResponse> HandleAsync(FailingRequest request, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("handler boom");
    }

    public class Recoverer : IRequestExceptionHandler<FailingRequest, EdgeResponse, InvalidOperationException>
    {
        public int Order => 0;

        public Task HandleAsync(FailingRequest request, InvalidOperationException exception,
            ExceptionHandlerState<EdgeResponse> state, CancellationToken cancellationToken)
        {
            state.SetHandled(new EdgeResponse { Value = "recovered" });
            return Task.CompletedTask;
        }
    }

    public class UnregisteredStage<TRequest, TResponse>(ILog logger) : PipeStage<TRequest, TResponse>(logger)
        where TRequest : class, IRequest<TResponse>
        where TResponse : class
    {
        protected override Task<StageResult<TRequest, TResponse>> ExecuteInternalAsync(
            Guid instanceId, TRequest request, CancellationToken cancellationToken)
            => Task.FromResult(StageResult.WithIndeterminateResult<TRequest, TResponse>(GetType()));
    }

    public class PassingValve : IValve<EdgeRequest, EdgeResponse>
    {
        public Task<Optional<EdgeResponse>> ExecuteAsync(EdgeRequest request, Downstream<EdgeResponse> downstream, CancellationToken cancellationToken)
            => downstream();
    }

    public class EchoStage(ILog logger) : ResponseAwarePipeStage<EdgeRequest, EdgeResponse>(logger)
    {
        public EdgeResponse? Seen { get; private set; } = new() { Value = "not called" };

        protected override Task<StageResult<EdgeRequest, EdgeResponse>> ExecuteInternalAsync(
            Guid instanceId, EdgeRequest request, Optional<EdgeResponse> currentResponse, CancellationToken cancellationToken)
        {
            Seen = currentResponse.HasValue ? currentResponse.Value : null;
            return Task.FromResult(StageResult.WithIndeterminateResult<EdgeRequest, EdgeResponse>(GetType()));
        }
    }

    private static IConduit Build(Action<IConduitConfigurationBuilder> configure, Action<IServiceCollection>? after = null)
    {
        var services = new ServiceCollection();
        services.AddConduit(configure, new Mock<ILog>().Object);
        after?.Invoke(services);
        return services.BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<IConduit>();
    }

    [Fact]
    public async Task PushAsync_Should_Throw_StageNotFoundException_For_A_Default_Stage_Missing_From_DI()
    {
        // Arrange: AddDefaultPreExecutionStage leaves DI registration to the caller, who forgot it.
        var conduit = Build(c =>
        {
            c.AddDefaultPreExecutionStage(typeof(UnregisteredStage<,>));
            c.RegisterHandler<EdgeRequest, EdgeResponse, EdgeHandler>();
        });

        // Act
        var exception = await Assert.ThrowsAsync<StageNotFoundException>(() => conduit.PushAsync(new EdgeRequest()));

        // Assert
        Assert.Contains("UnregisteredStage", exception.Message);
    }

    [Fact]
    public async Task PushAsync_Should_Throw_StageNotFoundException_For_A_Valve_Missing_From_DI()
    {
        // Arrange
        var conduit = Build(
            c => c.AddValve(typeof(PassingValve)).RegisterHandler<EdgeRequest, EdgeResponse, EdgeHandler>(),
            services => services.RemoveAll<PassingValve>());

        // Act
        var exception = await Assert.ThrowsAsync<StageNotFoundException>(() => conduit.PushAsync(new EdgeRequest()));

        // Assert
        Assert.Contains(nameof(PassingValve), exception.Message);
    }

    [Fact]
    public async Task PushWithDebugAsync_Should_Record_A_Metric_For_A_Stage_Whose_Exception_Was_Handled()
    {
        // Arrange
        var conduit = Build(c =>
        {
            c.RegisterHandler<FailingRequest, EdgeResponse, FailingHandler>();
            c.AddDescriptor(ServiceDescriptor.Transient<
                IRequestExceptionHandler<FailingRequest, EdgeResponse, InvalidOperationException>, Recoverer>());
        });

        // Act
        var result = await conduit.PushWithDebugAsync(new FailingRequest());

        // Assert
        Assert.Equal("recovered", result.Response!.Value);
        // Pipes name the handler step by its service type, not the implementation.
        Assert.Contains(nameof(IRequestHandler), Assert.Single(result.Metrics).Name);
    }

    [Fact]
    public async Task A_Response_Aware_Stage_Called_Without_A_Response_Should_See_Null()
    {
        // Arrange: IPipeStage.ExecuteAsync is still public on a response-aware stage.
        var stage = new EchoStage(new Mock<ILog>().Object);

        // Act
        var result = await ((IPipeStage<EdgeRequest, EdgeResponse>)stage).ExecuteAsync(Guid.NewGuid(), new EdgeRequest());

        // Assert
        Assert.Null(stage.Seen);
        Assert.True(result.IsSuccessful);
    }
}
