using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using conduit.Configuration;
using conduit.Exceptions.Handling;
using Microsoft.Extensions.DependencyInjection;

namespace conduit.Pipes;

/// <summary>
/// Resolves, orders, and invokes <see cref="IRequestExceptionHandler{TRequest,TResponse,TException}"/> /
/// <see cref="IRequestExceptionAction{TRequest,TException}"/> (when the failed stage is the pipe's
/// <see cref="IRequestHandler"/>) or <see cref="IStageExceptionHandler{TRequest,TResponse,TException}"/> /
/// <see cref="IStageExceptionAction{TRequest,TException}"/> (any other stage) for a caught exception, walking the
/// exception's real type hierarchy up to and including <see cref="Exception"/>.
/// </summary>
internal static class ExceptionHandlerRunner
{
    internal static async Task<(bool Handled, TResponse? Response)> RunAsync<TRequest, TResponse>(
        IServiceProvider provider,
        TRequest request,
        Exception exception,
        IPipeStage<TRequest, TResponse> failedStage,
        CancellationToken cancellationToken)
        where TRequest : class, IRequest<TResponse>
        where TResponse : class
    {
        var (actionInterface, handlerInterface) = failedStage is IRequestHandler
            ? (typeof(IRequestExceptionAction<,>), typeof(IRequestExceptionHandler<,,>))
            : (typeof(IStageExceptionAction<,>), typeof(IStageExceptionHandler<,,>));

        if (provider.GetRequiredService<DefaultPipeConfiguration>().RunExceptionActionsForAllExceptions)
        {
            await RunActions(exception);
            return await RunHandlers();
        }

        // MediatR's default (ApplyForUnhandledExceptions): actions observe only what the handlers didn't handle,
        // which includes an exception a handler throws in place of the original (ADR-0022).
        (bool Handled, TResponse? Response) result;
        try
        {
            result = await RunHandlers();
        }
        catch (Exception handlerException)
        {
            await RunActions(handlerException);
            throw;
        }

        if (!result.Handled) await RunActions(exception);
        return result;

        async Task RunActions(Exception observed)
        {
            foreach (var (instance, method) in Resolve(provider, observed, actionInterface, "ExecuteAsync",
                         ancestor => [typeof(TRequest), ancestor]))
            {
                await InvokeAsTask(method, instance, [request, observed, cancellationToken]);
            }
        }

        async Task<(bool Handled, TResponse? Response)> RunHandlers()
        {
            var state = new ExceptionHandlerState<TResponse>();
            foreach (var (instance, method) in Resolve(provider, exception, handlerInterface, "HandleAsync",
                         ancestor => [typeof(TRequest), typeof(TResponse), ancestor]))
            {
                await InvokeAsTask(method, instance, [request, exception, state, cancellationToken]);
                if (state.Handled) break;
            }
            return (state.Handled, state.Response);
        }
    }

    /// <summary>
    /// The registered participants for every type in <paramref name="exception"/>'s hierarchy, in ascending
    /// <see cref="IOrderedExceptionParticipant.Order"/> (stable, so ties keep most-derived-first, registration order).
    /// </summary>
    private static IEnumerable<(object Instance, MethodInfo Method)> Resolve(
        IServiceProvider provider, Exception exception, Type openInterface, string methodName, Func<Type, Type[]> closeOver)
        => ExceptionHierarchy(exception.GetType())
            .SelectMany(ancestor =>
            {
                var closed = openInterface.MakeGenericType(closeOver(ancestor));
                var method = closed.GetMethod(methodName)!;
                return provider.GetServices(closed).OfType<object>().Select(instance => (Instance: instance, Method: method));
            })
            .OrderBy(p => ((IOrderedExceptionParticipant)p.Instance).Order)
            .ToList();

    private static Task InvokeAsTask(MethodInfo method, object instance, object[] args)
    {
        try
        {
            return (Task)method.Invoke(instance, args)!;
        }
        catch (TargetInvocationException tie) when (tie.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(tie.InnerException).Throw();
            throw; // unreachable — ExceptionDispatchInfo.Throw() always throws, this satisfies the compiler's control-flow analysis
        }
    }

    private static IEnumerable<Type> ExceptionHierarchy(Type exceptionType)
    {
        var current = exceptionType;
        while (current is not null)
        {
            yield return current;
            if (current == typeof(Exception)) yield break;
            current = current.BaseType;
        }
    }
}
