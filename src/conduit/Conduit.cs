using System.Reflection;
using conduit.common;
using conduit.Exceptions;
using conduit.Notifications;
using conduit.Pipes;

namespace conduit;

/// <summary>
/// Represents the main entry point for pushing requests through the Conduit system.
/// This class orchestrates the discovery and execution of appropriate pipes for incoming requests.
/// </summary>
/// <param name="provider">The service provider used to resolve pipe instances.</param>
public class Conduit(IServiceProvider provider) : IConduit
{
    /// <inheritdoc/>
    public async Task<TResponse?> PushAsync<TResponse>(
        IRequest<TResponse> request, 
        CancellationToken cancellationToken = default)
        where TResponse : class
        => await PushInternalAsync<TResponse, TResponse>(
            nameof(IPipe<IRequest<TResponse>,TResponse>.PushAsync), 
            request,
            cancellationToken);

    /// <inheritdoc/>
    public async Task<DebugResult<TResponse?>> PushWithDebugAsync<TResponse>(
        IRequest<TResponse> request, 
        CancellationToken cancellationToken = default) where TResponse : class 
        => (await PushInternalAsync<DebugResult<TResponse>, TResponse>(
            nameof(IPipe<IRequest<TResponse>,TResponse>.PushWithDebugAsync), 
            request,
            cancellationToken))!;

    /// <inheritdoc/>
    public Task<object?> PushObjectAsync(object request, CancellationToken cancellationToken = default)
        => PushRuntimeTyped<object?>(nameof(PushAsObjectAsync), request, cancellationToken);

    /// <inheritdoc/>
    public Task<DebugResult<object?>> PushObjectWithDebugAsync(
        object request,
        CancellationToken cancellationToken = default)
        => PushRuntimeTyped<DebugResult<object?>>(nameof(PushWithDebugAsObjectAsync), request, cancellationToken);

    /// <summary>
    /// Closes <paramref name="typedMethod"/> over the request's response type and calls it, so a runtime-typed push
    /// goes through the same typed path as a compile-time one. Async, so an invalid request faults the returned
    /// task, as it does for <see cref="PushAsync{TResponse}"/>.
    /// </summary>
    private async Task<T> PushRuntimeTyped<T>(string typedMethod, object request, CancellationToken cancellationToken)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));

        var requestType = request.GetType();
        var responseTypes = requestType.GetInterfaces()
            .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequest<>))
            .Select(i => i.GetGenericArguments()[0])
            .ToArray();
        if (responseTypes.Length != 1)
            throw new ArgumentException(
                $"{requestType.GetGenericName()} must implement exactly one IRequest<TResponse> to be pushed without " +
                $"a compile-time response type, but implements {responseTypes.Length}.", nameof(request));

        var method = typeof(Conduit)
            .GetMethod(typedMethod, BindingFlags.NonPublic | BindingFlags.Instance)!
            .MakeGenericMethod(responseTypes[0]);
        return await (Task<T>)method.Invoke(this, [request, cancellationToken])!;
    }

    private async Task<object?> PushAsObjectAsync<TResponse>(
        IRequest<TResponse> request,
        CancellationToken cancellationToken)
        where TResponse : class
        => await PushAsync(request, cancellationToken);

    private async Task<DebugResult<object?>> PushWithDebugAsObjectAsync<TResponse>(
        IRequest<TResponse> request,
        CancellationToken cancellationToken)
        where TResponse : class
    {
        var result = await PushWithDebugAsync(request, cancellationToken);
        return new DebugResult<object?>(result.Response, result.OverallDurationMs, result.Metrics, result.ShortCircuited);
    }

    private async Task<T?> PushInternalAsync<T, TResponse>(
        string pushMethod, 
        IRequest<TResponse> request, 
        CancellationToken cancellationToken = default)
        where TResponse : class
    {
        if (request is null) throw new ArgumentNullException(nameof(request));

        var requestType = request.GetType();
        var responseType = typeof(TResponse);
        var pipeType = typeof(IPipe<,>);
        var pipeGenericType = pipeType.MakeGenericType(requestType, responseType);
        
        var pipe = provider.GetService(pipeGenericType);
        if (pipe is null)
            throw new PipeNotFoundException($"Implementation for Pipe {pipeGenericType.GetGenericName()} not found");

        var method = pipeGenericType.GetMethod(pushMethod);
        var result = await ((Task<T?>)method?.Invoke(pipe, [request, cancellationToken])!)!;
        return result;
    }

    /// <inheritdoc/>
    public async Task PublishAsync<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
        where TNotification : INotification
        => await new Publication(provider).PublishAsync(notification, cancellationToken);

    /// <inheritdoc/>
    public async Task PublishObjectAsync(object notification, CancellationToken cancellationToken = default)
        => await new Publication(provider).PublishAsync(notification, cancellationToken);
}
