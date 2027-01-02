using conduit.Exceptions;
using conduit.Exceptions.Handling;
using conduit.logging;
using conduit.Pipes;
using conduit.Pipes.Stages;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace conduit.tests.Pipes;

public class ValveTests
{
    public class FlowRequest : IRequest<FlowResponse>;

    public class FlowResponse
    {
        public string Value { get; set; } = string.Empty;
    }

    public class Trace
    {
        public List<string> Steps { get; } = [];
        public CancellationToken HandlerToken { get; set; }
        public CancellationToken ValveToken { get; set; }
    }

    public class FlowHandler(ILog logger, Trace trace) : RequestHandler<FlowRequest, FlowResponse>(logger)
    {
        public override Task<FlowResponse> HandleAsync(FlowRequest request, CancellationToken cancellationToken = default)
        {
            trace.Steps.Add("handler");
            trace.HandlerToken = cancellationToken;
            return Task.FromResult(new FlowResponse { Value = "handled" });
        }
    }

    public class TracingValve(Trace trace) : IValve<FlowRequest, FlowResponse>
    {
        public async Task<Optional<FlowResponse>> ExecuteAsync(FlowRequest request, Downstream<FlowResponse> downstream, CancellationToken cancellationToken)
        {
            trace.Steps.Add("before");
            var response = await downstream();
            trace.Steps.Add("after");
            return response;
        }
    }

    public class ReplacingValve : IValve<FlowRequest, FlowResponse>
    {
        public async Task<Optional<FlowResponse>> ExecuteAsync(FlowRequest request, Downstream<FlowResponse> downstream, CancellationToken cancellationToken)
        {
            var response = await downstream();
            return new FlowResponse { Value = response.Value.Value + "+replaced" };
        }
    }

    public class ClosedValve(Trace trace) : IValve<FlowRequest, FlowResponse>
    {
        public Task<Optional<FlowResponse>> ExecuteAsync(FlowRequest request, Downstream<FlowResponse> downstream, CancellationToken cancellationToken)
        {
            trace.Steps.Add("closed");
            return Task.FromResult<Optional<FlowResponse>>(new FlowResponse { Value = "cached" });
        }
    }

    public class PostStage(ILog logger, Trace trace) : ResponseAwarePipeStage<FlowRequest, FlowResponse>(logger)
    {
        protected override Task<StageResult<FlowRequest, FlowResponse>> ExecuteInternalAsync(
            Guid instanceId, FlowRequest request, Optional<FlowResponse> currentResponse, CancellationToken cancellationToken)
        {
            trace.Steps.Add($"post:{(currentResponse.HasValue ? currentResponse.Value.Value : null)}");
            return Task.FromResult(StageResult.WithIndeterminateResult<FlowRequest, FlowResponse>(GetType()));
        }
    }

    public class NamedValve<TName>(Trace trace) : IValve<FlowRequest, FlowResponse>
    {
        public async Task<Optional<FlowResponse>> ExecuteAsync(FlowRequest request, Downstream<FlowResponse> downstream, CancellationToken cancellationToken)
        {
            trace.Steps.Add($"{typeof(TName).Name}:in");
            var response = await downstream();
            trace.Steps.Add($"{typeof(TName).Name}:out");
            return response;
        }
    }

    public class Outer;
    public class Inner;

    public interface IAudited;

    public class AuditedRequest : IRequest<FlowResponse>, IAudited;

    public class AuditedHandler(ILog logger) : RequestHandler<AuditedRequest, FlowResponse>(logger)
    {
        public override Task<FlowResponse> HandleAsync(AuditedRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(new FlowResponse { Value = "audited" });
    }

    public class AuditValve<TRequest, TResponse>(Trace trace) : IValve<TRequest, TResponse>
        where TRequest : class, IRequest<TResponse>, IAudited
        where TResponse : class
    {
        public Task<Optional<TResponse>> ExecuteAsync(TRequest request, Downstream<TResponse> downstream, CancellationToken cancellationToken)
        {
            trace.Steps.Add($"audit:{typeof(TRequest).Name}");
            return downstream();
        }
    }

    public class AuditedOnlyValve(Trace trace) : IValve<AuditedRequest, FlowResponse>
    {
        public Task<Optional<FlowResponse>> ExecuteAsync(AuditedRequest request, Downstream<FlowResponse> downstream, CancellationToken cancellationToken)
        {
            trace.Steps.Add("audited-only");
            return downstream();
        }
    }

    public class ThrowingValve : IValve<FlowRequest, FlowResponse>
    {
        public Task<Optional<FlowResponse>> ExecuteAsync(FlowRequest request, Downstream<FlowResponse> downstream, CancellationToken cancellationToken)
            => throw new InvalidOperationException("valve boom");
    }

    public class RecoveringRequestHandler : IRequestExceptionHandler<FlowRequest, FlowResponse, InvalidOperationException>
    {
        public int Order => 0;

        public Task HandleAsync(FlowRequest request, InvalidOperationException exception,
            ExceptionHandlerState<FlowResponse> state, CancellationToken cancellationToken)
        {
            state.SetHandled(new FlowResponse { Value = $"recovered:{exception.Message}" });
            return Task.CompletedTask;
        }
    }

    public class TimeoutValve(Trace trace) : IValve<FlowRequest, FlowResponse>
    {
        public async Task<Optional<FlowResponse>> ExecuteAsync(FlowRequest request, Downstream<FlowResponse> downstream, CancellationToken cancellationToken)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            trace.ValveToken = timeout.Token;
            return await downstream(timeout.Token);
        }
    }

    public class HandlerAwareValve<TRequest, TResponse, THandler> : IValve<TRequest, TResponse>
        where TRequest : class, IRequest<TResponse>
        where TResponse : class
    {
        public Task<Optional<TResponse>> ExecuteAsync(TRequest request, Downstream<TResponse> downstream, CancellationToken cancellationToken)
            => downstream();
    }

    public class SwappedValve<TResponse, TRequest> : IValve<TRequest, TResponse>
        where TRequest : class, IRequest<TResponse>
        where TResponse : class
    {
        public Task<Optional<TResponse>> ExecuteAsync(TRequest request, Downstream<TResponse> downstream, CancellationToken cancellationToken)
            => downstream();
    }

    public class NoResponseRequest : IRequest<FlowResponse>;

    public class NoResponseHandler(ILog logger, Trace trace) : RequestHandler<NoResponseRequest, FlowResponse>(logger)
    {
        public override Task<FlowResponse> HandleAsync(NoResponseRequest request, CancellationToken cancellationToken = default)
        {
            trace.Steps.Add("handler");
            return Task.FromResult<FlowResponse>(null!);
        }
    }

    public class NullCheckingValve(Trace trace) : IValve<NoResponseRequest, FlowResponse>
    {
        public async Task<Optional<FlowResponse>> ExecuteAsync(NoResponseRequest request, Downstream<FlowResponse> downstream, CancellationToken cancellationToken)
        {
            var response = await downstream();
            trace.Steps.Add(!response.HasValue ? "valve:none" : $"valve:{response.Value.Value}");
            return response;
        }
    }

    public class EmptyClosedValve : IValve<FlowRequest, FlowResponse>
    {
        public Task<Optional<FlowResponse>> ExecuteAsync(FlowRequest request, Downstream<FlowResponse> downstream, CancellationToken cancellationToken)
            => Task.FromResult(Optional<FlowResponse>.None);
    }

    public class CancellationObservingHandler(ILog logger) : RequestHandler<CancellableRequest, FlowResponse>(logger)
    {
        public override Task<FlowResponse> HandleAsync(CancellableRequest request, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new FlowResponse { Value = "handled" });
        }
    }

    public class CancellableRequest : IRequest<FlowResponse>;

    public class SelfCancellingOpenValve<TRequest, TResponse> : IValve<TRequest, TResponse>
        where TRequest : CancellableRequest, IRequest<TResponse>
        where TResponse : class
    {
        public Task<Optional<TResponse>> ExecuteAsync(TRequest request, Downstream<TResponse> downstream, CancellationToken cancellationToken)
        {
            using var timeout = new CancellationTokenSource();
            timeout.Cancel();
            return downstream(timeout.Token);
        }
    }

    public class AuditedVoidRequest : IRequest, IAudited;

    public class AuditedVoidHandler(ILog logger, Trace trace) : RequestHandler<AuditedVoidRequest>(logger)
    {
        public override Task HandleAsync(AuditedVoidRequest request, CancellationToken cancellationToken = default)
        {
            trace.Steps.Add("void-handler");
            return Task.CompletedTask;
        }
    }

    private static (IConduit Conduit, Trace Trace) Build(Action<IConduitConfigurationBuilder> configure)
    {
        var services = new ServiceCollection();
        var trace = new Trace();
        services.AddSingleton(trace);
        services.AddConduit(configure, new Mock<ILog>().Object);
        return (services.BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<IConduit>(), trace);
    }

    [Fact]
    public async Task PushAsync_Should_Run_A_Valve_Before_And_After_The_Handler()
    {
        // Arrange
        var (conduit, trace) = Build(c => c
            .AddValve(typeof(TracingValve))
            .RegisterHandler<FlowRequest, FlowResponse, FlowHandler>());

        // Act
        var response = await conduit.PushAsync(new FlowRequest());

        // Assert
        Assert.Equal("handled", response!.Value);
        Assert.Equal(["before", "handler", "after"], trace.Steps);
    }

    [Fact]
    public async Task PushAsync_Should_Return_The_Response_A_Valve_Replaces()
    {
        // Arrange
        var (conduit, _) = Build(c => c
            .AddValve(typeof(ReplacingValve))
            .RegisterHandler<FlowRequest, FlowResponse, FlowHandler>());

        // Act
        var response = await conduit.PushAsync(new FlowRequest());

        // Assert
        Assert.Equal("handled+replaced", response!.Value);
    }

    [Fact]
    public async Task PushAsync_Should_Skip_The_Handler_When_A_Valve_Does_Not_Call_Downstream_And_Still_Run_Post_Stages()
    {
        // Arrange
        var (conduit, trace) = Build(c => c
            .AddValve(typeof(ClosedValve))
            .RegisterPipe<FlowRequest, FlowResponse>(p =>
            {
                p.AddHandler<FlowHandler>();
                p.AddStage<PostStage>();
            }));

        // Act
        var response = await conduit.PushAsync(new FlowRequest());

        // Assert
        Assert.Equal("cached", response!.Value);
        Assert.Equal(["closed", "post:cached"], trace.Steps);
    }

    [Fact]
    public async Task PushAsync_Should_Run_The_First_Added_Valve_Outermost()
    {
        // Arrange
        var (conduit, trace) = Build(c => c
            .AddValve(typeof(NamedValve<Outer>))
            .AddValve(typeof(NamedValve<Inner>))
            .RegisterHandler<FlowRequest, FlowResponse, FlowHandler>());

        // Act
        await conduit.PushAsync(new FlowRequest());

        // Assert
        Assert.Equal(["Outer:in", "Inner:in", "handler", "Inner:out", "Outer:out"], trace.Steps);
    }

    [Fact]
    public async Task PushAsync_Should_Run_A_Pipes_Own_Valve_Inside_The_Global_Valves()
    {
        // Arrange
        var (conduit, trace) = Build(c => c
            .AddValve(typeof(NamedValve<Outer>))
            .RegisterPipe<FlowRequest, FlowResponse>(p => p
                .AddValve<NamedValve<Inner>>()
                .AddHandler<FlowHandler>()));

        // Act
        await conduit.PushAsync(new FlowRequest());

        // Assert
        Assert.Equal(["Outer:in", "Inner:in", "handler", "Inner:out", "Outer:out"], trace.Steps);
    }

    [Fact]
    public async Task PushAsync_Should_Apply_A_Valve_Only_To_The_Pipes_It_Fits()
    {
        // Arrange: an open valve constrained to IAudited requests, and a closed valve for AuditedRequest only.
        var (conduit, trace) = Build(c => c
            .AddValve(typeof(AuditValve<,>))
            .AddValve(typeof(AuditedOnlyValve))
            .RegisterHandler<FlowRequest, FlowResponse, FlowHandler>()
            .RegisterHandler<AuditedRequest, FlowResponse, AuditedHandler>());

        // Act
        await conduit.PushAsync(new FlowRequest());
        await conduit.PushAsync(new AuditedRequest());

        // Assert: neither valve wrapped FlowRequest; both wrapped AuditedRequest.
        Assert.Equal(["handler", "audit:AuditedRequest", "audited-only"], trace.Steps);
    }

    [Fact]
    public async Task PushAsync_Should_Send_A_Valves_Exception_To_The_Request_Exception_Handlers()
    {
        // Arrange: valves and the handler form one handler step, so a valve's exception is a handler exception.
        var (conduit, _) = Build(c =>
        {
            c.AddValve(typeof(ThrowingValve)).RegisterHandler<FlowRequest, FlowResponse, FlowHandler>();
            c.AddDescriptor(ServiceDescriptor.Transient<
                IRequestExceptionHandler<FlowRequest, FlowResponse, InvalidOperationException>, RecoveringRequestHandler>());
        });

        // Act
        var response = await conduit.PushAsync(new FlowRequest());

        // Assert
        Assert.Equal("recovered:valve boom", response!.Value);
    }

    [Fact]
    public async Task PushAsync_Should_Give_The_Handler_The_Token_A_Valve_Passes_Downstream()
    {
        // Arrange
        var (conduit, trace) = Build(c => c
            .AddValve(typeof(TimeoutValve))
            .RegisterHandler<FlowRequest, FlowResponse, FlowHandler>());

        // Act
        await conduit.PushAsync(new FlowRequest());

        // Assert
        Assert.True(trace.ValveToken.CanBeCanceled);
        Assert.Equal(trace.ValveToken, trace.HandlerToken);
    }

    [Fact]
    public async Task PushAsync_Should_Give_The_Handler_The_Push_Token_When_A_Valve_Passes_Default()
    {
        // Arrange: TracingValve calls downstream() with no token.
        var (conduit, trace) = Build(c => c
            .AddValve(typeof(TracingValve))
            .RegisterHandler<FlowRequest, FlowResponse, FlowHandler>());
        using var push = new CancellationTokenSource();

        // Act
        await conduit.PushAsync(new FlowRequest(), push.Token);

        // Assert
        Assert.Equal(push.Token, trace.HandlerToken);
    }

    [Theory]
    [InlineData(typeof(HandlerAwareValve<,,>))]
    [InlineData(typeof(SwappedValve<,>))]
    [InlineData(typeof(Trace))]
    [InlineData(typeof(List<string>))] // generic interfaces, none of them IValve<,>
    public void AddValve_Should_Reject_A_Type_That_Is_Not_A_Valve_Over_TRequest_And_TResponse(Type valve)
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        var act = () => services.AddConduit(c => c.AddValve(valve), new Mock<ILog>().Object);

        // Assert: rejected at configuration, not on the first push.
        var exception = Assert.Throws<ArgumentException>(act);
        Assert.Contains(valve.Name, exception.Message);
    }

    [Fact]
    public void AddValve_Should_Keep_The_Lifetime_The_Caller_Already_Registered()
    {
        // Arrange: the caller registers the valve as a singleton before adding Conduit.
        var services = new ServiceCollection();
        services.AddSingleton(new Trace());
        services.AddSingleton<TracingValve>();

        // Act
        services.AddConduit(c => c
            .AddValve(typeof(TracingValve))
            .RegisterPipe<FlowRequest, FlowResponse>(p => p.AddValve<TracingValve>().AddHandler<FlowHandler>()), new Mock<ILog>().Object);
        var provider = services.BuildServiceProvider();

        // Assert: Conduit's transient registration doesn't replace the caller's, and isn't added twice.
        Assert.Same(provider.GetRequiredService<TracingValve>(), provider.GetRequiredService<TracingValve>());
        Assert.Single(services, d => d.ServiceType == typeof(TracingValve));
    }

    [Fact]
    public async Task PushAsync_Should_Give_A_Valve_No_Response_When_The_Handler_Produces_None()
    {
        // Arrange
        var (conduit, trace) = Build(c => c
            .AddValve(typeof(NullCheckingValve))
            .RegisterHandler<NoResponseRequest, FlowResponse, NoResponseHandler>());

        // Act
        var response = await conduit.PushAsync(new NoResponseRequest());

        // Assert
        Assert.Null(response);
        Assert.Equal(["handler", "valve:none"], trace.Steps);
    }

    [Fact]
    public async Task PushAsync_Should_Leave_The_Response_Empty_When_A_Valve_Skips_The_Handler_And_Returns_None()
    {
        // Arrange
        var (conduit, trace) = Build(c => c
            .AddValve(typeof(EmptyClosedValve))
            .RegisterPipe<FlowRequest, FlowResponse>(p =>
            {
                p.AddHandler<FlowHandler>();
                p.AddStage<PostStage>();
            }));

        // Act
        var response = await conduit.PushAsync(new FlowRequest());

        // Assert: no response is like a handler's indeterminate result, so post stages see none either.
        Assert.Null(response);
        Assert.Equal(["post:"], trace.Steps);
    }

    [Fact]
    public async Task PushAsync_Should_Wrap_The_Cancellation_Of_A_Token_A_Valve_Cancels_Itself()
    {
        // Arrange: only the push's own token passes through unwrapped (ADR-0018); a valve's timeout fails the handler step.
        var (conduit, _) = Build(c => c
            .AddValve(typeof(SelfCancellingOpenValve<,>))
            .RegisterHandler<CancellableRequest, FlowResponse, CancellationObservingHandler>());

        // Act
        var act = () => conduit.PushAsync(new CancellableRequest());

        // Assert
        var exception = await Assert.ThrowsAsync<StageFailedException>(act);
        Assert.IsAssignableFrom<OperationCanceledException>(exception.InnerException);
    }

    [Fact]
    public async Task PushAsync_Should_Wrap_The_Handler_Of_A_Void_Request()
    {
        // Arrange
        var (conduit, trace) = Build(c => c
            .AddValve(typeof(AuditValve<,>))
            .RegisterHandler<AuditedVoidRequest, Unit, AuditedVoidHandler>());

        // Act
        var response = await conduit.PushAsync(new AuditedVoidRequest());

        // Assert
        Assert.Equal(Unit.Value, response);
        Assert.Equal(["audit:AuditedVoidRequest", "void-handler"], trace.Steps);
    }

    [Fact]
    public async Task PushAsync_Should_Give_A_Response_Aware_Post_Stage_The_Response_A_Valve_Replaces()
    {
        // Arrange
        var (conduit, trace) = Build(c => c
            .AddValve(typeof(ReplacingValve))
            .RegisterPipe<FlowRequest, FlowResponse>(p =>
            {
                p.AddHandler<FlowHandler>();
                p.AddStage<PostStage>();
            }));

        // Act
        await conduit.PushAsync(new FlowRequest());

        // Assert
        Assert.Equal(["handler", "post:handled+replaced"], trace.Steps);
    }

    [Fact]
    public async Task PushAsync_Should_Apply_A_Global_Open_Valve_To_A_RegisterPipe_Pipe()
    {
        // Arrange
        var (conduit, trace) = Build(c => c
            .AddValve(typeof(AuditValve<,>))
            .RegisterPipe<AuditedRequest, FlowResponse>(p => p.AddHandler<AuditedHandler>()));

        // Act
        var response = await conduit.PushAsync(new AuditedRequest());

        // Assert
        Assert.Equal("audited", response!.Value);
        Assert.Equal(["audit:AuditedRequest"], trace.Steps);
    }

    [Fact]
    public async Task PushAsync_Should_Run_No_Valves_In_A_RegisterPipe_Pipe_Without_A_Handler_Stage()
    {
        // Arrange
        var (conduit, trace) = Build(c => c
            .AddValve(typeof(TracingValve))
            .RegisterPipe<FlowRequest, FlowResponse>(p => p.AddStage<PostStage>()));

        // Act
        await conduit.PushAsync(new FlowRequest());

        // Assert
        Assert.Equal(["post:"], trace.Steps);
    }
}
