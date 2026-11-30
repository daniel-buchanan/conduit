using conduit.Exceptions;
using conduit.Exceptions.Handling;
using conduit.logging;
using conduit.Pipes;
using conduit.Pipes.Stages;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace conduit.tests.Exceptions.Handling;

/// <summary>
/// Exception actions run only for exceptions no exception handler handled, unless
/// RunExceptionActionsForAllExceptions is configured (ADR-0022).
/// </summary>
public class ExceptionActionOrderingTests
{
    public class Calls : List<string>;

    public class OrderRequest : IRequest<OrderResponse>;

    public class OrderResponse
    {
        public string Value { get; set; } = string.Empty;
    }

    public class ThrowingHandler(ILog logger) : RequestHandler<OrderRequest, OrderResponse>(logger)
    {
        public override Task<OrderResponse> HandleAsync(OrderRequest request, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("boom");
    }

    public class ThrowingPreStage(ILog logger) : PipeStage<OrderRequest, OrderResponse>(logger)
    {
        protected override Task<StageResult<OrderRequest, OrderResponse>> ExecuteInternalAsync(
            Guid instanceId, OrderRequest request, CancellationToken cancellationToken)
            => throw new InvalidOperationException("boom");
    }

    public class RecoveringHandler(Calls calls) : IRequestExceptionHandler<OrderRequest, OrderResponse, InvalidOperationException>
    {
        public int Order => 0;

        public Task HandleAsync(OrderRequest request, InvalidOperationException exception,
            ExceptionHandlerState<OrderResponse> state, CancellationToken cancellationToken)
        {
            calls.Add("handler");
            state.SetHandled(new OrderResponse { Value = "recovered" });
            return Task.CompletedTask;
        }
    }

    public class DecliningHandler(Calls calls) : IRequestExceptionHandler<OrderRequest, OrderResponse, InvalidOperationException>
    {
        public int Order => 0;

        public Task HandleAsync(OrderRequest request, InvalidOperationException exception,
            ExceptionHandlerState<OrderResponse> state, CancellationToken cancellationToken)
        {
            calls.Add("handler");
            return Task.CompletedTask;
        }
    }

    public class AlertAction(Calls calls) : IRequestExceptionAction<OrderRequest, InvalidOperationException>
    {
        public int Order => 0;

        public Task ExecuteAsync(OrderRequest request, InvalidOperationException exception, CancellationToken cancellationToken)
        {
            calls.Add("action");
            return Task.CompletedTask;
        }
    }

    public class FailingHandler(Calls calls) : IRequestExceptionHandler<OrderRequest, OrderResponse, InvalidOperationException>
    {
        public int Order => 0;

        public Task HandleAsync(OrderRequest request, InvalidOperationException exception,
            ExceptionHandlerState<OrderResponse> state, CancellationToken cancellationToken)
        {
            calls.Add("handler");
            throw new NotSupportedException("handler failed");
        }
    }

    public class HandlerFailureAction(Calls calls) : IRequestExceptionAction<OrderRequest, NotSupportedException>
    {
        public int Order => 0;

        public Task ExecuteAsync(OrderRequest request, NotSupportedException exception, CancellationToken cancellationToken)
        {
            calls.Add($"action:{exception.Message}");
            return Task.CompletedTask;
        }
    }

    public class DecliningStageHandler(Calls calls) : IStageExceptionHandler<OrderRequest, OrderResponse, InvalidOperationException>
    {
        public int Order => 0;

        public Task HandleAsync(OrderRequest request, InvalidOperationException exception,
            ExceptionHandlerState<OrderResponse> state, CancellationToken cancellationToken)
        {
            calls.Add("handler");
            return Task.CompletedTask;
        }
    }

    public class RecoveringStageHandler(Calls calls) : IStageExceptionHandler<OrderRequest, OrderResponse, InvalidOperationException>
    {
        public int Order => 0;

        public Task HandleAsync(OrderRequest request, InvalidOperationException exception,
            ExceptionHandlerState<OrderResponse> state, CancellationToken cancellationToken)
        {
            calls.Add("handler");
            state.SetHandled(new OrderResponse { Value = "recovered" });
            return Task.CompletedTask;
        }
    }

    public class AlertStageAction(Calls calls) : IStageExceptionAction<OrderRequest, InvalidOperationException>
    {
        public int Order => 0;

        public Task ExecuteAsync(OrderRequest request, InvalidOperationException exception, CancellationToken cancellationToken)
        {
            calls.Add("action");
            return Task.CompletedTask;
        }
    }

    private static (IPipe<OrderRequest, OrderResponse> Pipe, Calls Calls) Build(
        Action<IConduitPipeBuilder<OrderRequest, OrderResponse>> pipe,
        Action<IServiceCollection> participants,
        Action<IConduitConfigurationBuilder>? configure = null)
    {
        var calls = new Calls();
        var services = new ServiceCollection();
        services.AddConduit(c =>
        {
            configure?.Invoke(c);
            c.RegisterPipe(pipe);
        }, new Mock<ILog>().Object);
        services.AddSingleton(calls);
        participants(services);
        var provider = services.BuildServiceProvider();
        return (provider.GetRequiredService<IPipe<OrderRequest, OrderResponse>>(), calls);
    }

    [Fact]
    public async Task A_Request_Exception_Action_Should_Not_Run_When_A_Handler_Handled_The_Exception()
    {
        var (pipe, calls) = Build(p => p.AddHandler<ThrowingHandler>(), s =>
        {
            s.AddTransient<IRequestExceptionHandler<OrderRequest, OrderResponse, InvalidOperationException>, RecoveringHandler>();
            s.AddTransient<IRequestExceptionAction<OrderRequest, InvalidOperationException>, AlertAction>();
        });

        var response = await pipe.PushAsync(new OrderRequest());

        Assert.Equal("recovered", response!.Value);
        Assert.Equal(["handler"], calls);
    }

    [Fact]
    public async Task A_Request_Exception_Action_Should_Run_After_The_Handlers_When_None_Handled_The_Exception()
    {
        var (pipe, calls) = Build(p => p.AddHandler<ThrowingHandler>(), s =>
        {
            s.AddTransient<IRequestExceptionHandler<OrderRequest, OrderResponse, InvalidOperationException>, DecliningHandler>();
            s.AddTransient<IRequestExceptionAction<OrderRequest, InvalidOperationException>, AlertAction>();
        });

        await Assert.ThrowsAsync<StageFailedException>(() => pipe.PushAsync(new OrderRequest()));

        Assert.Equal(["handler", "action"], calls);
    }

    [Fact]
    public async Task A_Stage_Exception_Action_Should_Not_Run_When_A_Handler_Handled_The_Exception()
    {
        var (pipe, calls) = Build(p =>
        {
            p.AddStage<ThrowingPreStage>();
            p.AddHandler<ThrowingHandler>();
        }, s =>
        {
            s.AddTransient<IStageExceptionHandler<OrderRequest, OrderResponse, InvalidOperationException>, RecoveringStageHandler>();
            s.AddTransient<IStageExceptionAction<OrderRequest, InvalidOperationException>, AlertStageAction>();
        });

        var response = await pipe.PushAsync(new OrderRequest());

        Assert.Equal("recovered", response!.Value);
        Assert.Equal(["handler"], calls);
    }

    [Fact]
    public async Task RunExceptionActionsForAllExceptions_Should_Run_Actions_Before_The_Handlers_Even_When_Handled()
    {
        var (pipe, calls) = Build(p => p.AddHandler<ThrowingHandler>(), s =>
        {
            s.AddTransient<IRequestExceptionHandler<OrderRequest, OrderResponse, InvalidOperationException>, RecoveringHandler>();
            s.AddTransient<IRequestExceptionAction<OrderRequest, InvalidOperationException>, AlertAction>();
        }, c => c.RunExceptionActionsForAllExceptions());

        var response = await pipe.PushAsync(new OrderRequest());

        Assert.Equal("recovered", response!.Value);
        Assert.Equal(["action", "handler"], calls);
    }

    [Fact]
    public async Task When_A_Handler_Throws_The_Actions_For_The_Handlers_Exception_Should_Run_Not_The_Original()
    {
        // Matches MediatR, whose action behavior wraps its handler behavior and so sees the handler's exception.
        var (pipe, calls) = Build(p => p.AddHandler<ThrowingHandler>(), s =>
        {
            s.AddTransient<IRequestExceptionHandler<OrderRequest, OrderResponse, InvalidOperationException>, FailingHandler>();
            s.AddTransient<IRequestExceptionAction<OrderRequest, InvalidOperationException>, AlertAction>();
            s.AddTransient<IRequestExceptionAction<OrderRequest, NotSupportedException>, HandlerFailureAction>();
        });

        await Assert.ThrowsAsync<NotSupportedException>(() => pipe.PushAsync(new OrderRequest()));

        Assert.Equal(["handler", "action:handler failed"], calls);
    }

    [Fact]
    public async Task A_Stage_Exception_Action_Should_Run_After_The_Handlers_When_None_Handled_The_Exception()
    {
        var (pipe, calls) = Build(p =>
        {
            p.AddStage<ThrowingPreStage>();
            p.AddHandler<ThrowingHandler>();
        }, s =>
        {
            s.AddTransient<IStageExceptionHandler<OrderRequest, OrderResponse, InvalidOperationException>, DecliningStageHandler>();
            s.AddTransient<IStageExceptionAction<OrderRequest, InvalidOperationException>, AlertStageAction>();
        });

        await Assert.ThrowsAsync<StageFailedException>(() => pipe.PushAsync(new OrderRequest()));

        Assert.Equal(["handler", "action"], calls);
    }

    [Fact]
    public async Task RunExceptionActionsForAllExceptions_Should_Run_Stage_Actions_Before_The_Handlers_Even_When_Handled()
    {
        var (pipe, calls) = Build(p =>
        {
            p.AddStage<ThrowingPreStage>();
            p.AddHandler<ThrowingHandler>();
        }, s =>
        {
            s.AddTransient<IStageExceptionHandler<OrderRequest, OrderResponse, InvalidOperationException>, RecoveringStageHandler>();
            s.AddTransient<IStageExceptionAction<OrderRequest, InvalidOperationException>, AlertStageAction>();
        }, c => c.RunExceptionActionsForAllExceptions());

        var response = await pipe.PushAsync(new OrderRequest());

        Assert.Equal("recovered", response!.Value);
        Assert.Equal(["action", "handler"], calls);
    }
}
