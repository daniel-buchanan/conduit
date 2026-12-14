using conduit.Notifications;
using Microsoft.Extensions.DependencyInjection;

namespace conduit;

/// <summary>
/// Defines the contract for a builder that configures the Conduit system.
/// </summary>
public interface IConduitConfigurationBuilder
{
    /// <summary>
    /// Adds a service descriptor to the configuration.
    /// </summary>
    /// <param name="descriptor">The service descriptor to add.</param>
    void AddDescriptor(ServiceDescriptor descriptor);

    /// <summary>
    /// Determines whether a service descriptor for the specified service type has already been added to this
    /// configuration, e.g. so a cross-assembly extension method can guard against being applied more than once
    /// without downcasting to a concrete builder implementation (see ADR-0007, ADR-0011).
    /// </summary>
    /// <typeparam name="TService">The service type to check for.</typeparam>
    /// <returns><c>true</c> if a descriptor for <typeparamref name="TService"/> has already been added; otherwise <c>false</c>.</returns>
    bool HasDescriptor<TService>();

    /// <summary>
    /// Adds a pre-execution stage to be applied to all pipes by default. An open generic stage applies only to
    /// the pipes whose types satisfy its generic constraints (ADR-0021).
    /// </summary>
    /// <param name="stage">The type of the pre-execution stage.</param>
    void AddDefaultPreExecutionStage(Type stage);

    /// <summary>
    /// Adds a post-execution stage to be applied to all pipes by default. An open generic stage applies only to
    /// the pipes whose types satisfy its generic constraints (ADR-0021).
    /// </summary>
    /// <param name="stage">The type of the post-execution stage.</param>
    void AddDefaultPostExecutionStage(Type stage);

    /// <summary>
    /// Adds a valve that wraps the handler of every pipe it fits, and registers it in the container as transient unless it is already registered.
    /// Valves run in the order added: the first is outermost. An open generic valve applies only to the pipes whose
    /// types satisfy its generic constraints; a closed valve applies only to its own request/response pair (ADR-0026).
    /// </summary>
    /// <param name="valve">The valve type, open generic or closed, implementing <c>IValve&lt;TRequest, TResponse&gt;</c>.</param>
    /// <returns>The current configuration builder instance.</returns>
    /// <exception cref="ArgumentException">
    /// The type is not an <c>IValve&lt;TRequest, TResponse&gt;</c>, or is an open generic type that doesn't take
    /// exactly (TRequest, TResponse), in that order.
    /// </exception>
    IConduitConfigurationBuilder AddValve(Type valve);

    /// <summary>
    /// Registers a request handler with the Conduit system.
    /// </summary>
    /// <typeparam name="TRequest">The type of the request.</typeparam>
    /// <typeparam name="TResponse">The type of the response.</typeparam>
    /// <typeparam name="THandler">The interface type of the handler.</typeparam>
    /// <param name="configure">An optional action to configure this registration, e.g. to exclude it from default validation.</param>
    /// <returns>The current configuration builder instance.</returns>
    IConduitConfigurationBuilder RegisterHandler<TRequest, TResponse, THandler>(Action<IHandlerRegistrationOptions>? configure = null)
        where TRequest : class, IRequest<TResponse>
        where TResponse : class
        where THandler : IRequestHandler<TRequest, TResponse>;

    /// <summary>
    /// Registers all request handlers found in the assembly of the specified locator type.
    /// </summary>
    /// <typeparam name="TLocator">A type from the assembly to scan for handlers.</typeparam>
    /// <returns>The current configuration builder instance.</returns>
    IConduitConfigurationBuilder RegisterHandlersFromAssemblyContaining<TLocator>();

    /// <summary>
    /// Registers, as <c>Scoped</c>, every exception handler and action found in the assembly of the specified
    /// locator type — each concrete implementation of <c>IRequestExceptionHandler</c>, <c>IRequestExceptionAction</c>,
    /// <c>IStageExceptionHandler</c> or <c>IStageExceptionAction</c>, under every closed interface it implements.
    /// </summary>
    /// <typeparam name="TLocator">A type from the assembly to scan for exception handlers and actions.</typeparam>
    /// <returns>The current configuration builder instance.</returns>
    /// <exception cref="InvalidOperationException">
    /// A discovered type is itself generic (e.g. <c>LogAll&lt;TRequest&gt;</c>). The container cannot register
    /// it from a scan; register each closed form by hand instead.
    /// </exception>
    IConduitConfigurationBuilder RegisterExceptionHandlersFromAssemblyContaining<TLocator>();

    /// <summary>
    /// Runs exception actions for every caught exception, before any exception handler, instead of the default:
    /// after the exception handlers, and only when none of them handled the exception (ADR-0022).
    /// </summary>
    /// <returns>The current configuration builder instance.</returns>
    IConduitConfigurationBuilder RunExceptionActionsForAllExceptions();

    /// <summary>
    /// Registers a custom pipe for a specific request and response type.
    /// </summary>
    /// <typeparam name="TRequest">The type of the request.</typeparam>
    /// <typeparam name="TResponse">The type of the response.</typeparam>
    /// <param name="configure">An action to configure the pipe builder.</param>
    /// <returns>The current configuration builder instance.</returns>
    IConduitConfigurationBuilder RegisterPipe<TRequest, TResponse>(
        Action<IConduitPipeBuilder<TRequest, TResponse>> configure)
        where TRequest : class, IRequest<TResponse>
        where TResponse : class;

    /// <summary>
    /// Registers all pipes found in the assembly of the specified locator type.
    /// </summary>
    /// <typeparam name="TLocator">A type from the assembly to scan for pipes.</typeparam>
    /// <returns>The current configuration builder instance.</returns>
    IConduitConfigurationBuilder RegisterPipesFromAssemblyContaining<TLocator>();

    /// <summary>
    /// Registers an outlet for a notification type, as scoped. Registering the same outlet for the same notification
    /// type again does nothing, so it runs once (ADR-0027).
    /// </summary>
    /// <typeparam name="TNotification">The notification type the outlet accepts.</typeparam>
    /// <typeparam name="TOutlet">The outlet type.</typeparam>
    /// <returns>The current configuration builder instance.</returns>
    IConduitConfigurationBuilder RegisterOutlet<TNotification, TOutlet>()
        where TNotification : INotification
        where TOutlet : class, IOutlet<TNotification>;

    /// <summary>
    /// Chooses how a publish runs its outlets, replacing the default <c>SequentialManifold</c>. The manifold is
    /// registered as a singleton; the last call wins (ADR-0027).
    /// </summary>
    /// <typeparam name="TManifold">The manifold type, such as <c>ConcurrentManifold</c>.</typeparam>
    /// <returns>The current configuration builder instance.</returns>
    IConduitConfigurationBuilder UseManifold<TManifold>() where TManifold : class, IManifold;

    /// <summary>
    /// Registers, as scoped, every outlet found in the assembly of the specified locator type, under every closed
    /// <c>IOutlet&lt;TNotification&gt;</c> it implements. An outlet already registered for the same notification type
    /// isn't added again (ADR-0027).
    /// </summary>
    /// <typeparam name="TLocator">A type from the assembly to scan for outlets.</typeparam>
    /// <returns>The current configuration builder instance.</returns>
    /// <exception cref="InvalidOperationException">
    /// A discovered outlet is itself generic (e.g. <c>LogOutlet&lt;TNotification&gt;</c>). Register each closed form by
    /// hand instead.
    /// </exception>
    IConduitConfigurationBuilder RegisterOutletsFromAssemblyContaining<TLocator>();
}
