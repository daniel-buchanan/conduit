using conduit.Exceptions.Handling;
using conduit.logging;
using conduit.Pipes.Stages;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace conduit.tests.Exceptions.Handling;

public class ValueTypeResponseHandlingTests
{
    public class CountRequest : IRequest<int>;

    public class FiveStage(ILog logger) : PipeStage<CountRequest, int>(logger)
    {
        protected override Task<StageResult<CountRequest, int>> ExecuteInternalAsync(
            Guid instanceId, CountRequest request, CancellationToken cancellationToken)
            => Task.FromResult(StageResult.WithResult<CountRequest, int>(5, GetType()));
    }

    public class ThrowingHandler(ILog logger) : RequestHandler<CountRequest, int>(logger)
    {
        public override Task<int> HandleAsync(CountRequest request, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("handler boom");
    }

    public class ZeroRecoveringHandler : IRequestExceptionHandler<CountRequest, int, InvalidOperationException>
    {
        public int Order => 0;

        public Task HandleAsync(CountRequest request, InvalidOperationException exception, ExceptionHandlerState<int> state, CancellationToken cancellationToken)
        {
            state.SetHandled(0);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task A_Handler_That_Sets_A_Zero_Response_Should_ShortCircuit_With_Zero()
    {
        // Arrange: an earlier stage produced 5, so a zero mistaken for "no response" would surface as 5.
        var services = new ServiceCollection();
        services.AddConduit(c => c.RegisterPipe<CountRequest, int>(p =>
        {
            p.AddStage<FiveStage>();
            p.AddHandler<ThrowingHandler>();
        }), new Mock<ILog>().Object);
        services.AddTransient<IRequestExceptionHandler<CountRequest, int, InvalidOperationException>, ZeroRecoveringHandler>();
        var conduit = services.BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<IConduit>();

        // Act
        var result = await conduit.PushWithDebugAsync(new CountRequest());

        // Assert
        Assert.Equal(0, result.Response);
        Assert.True(result.ShortCircuited);
    }
}
