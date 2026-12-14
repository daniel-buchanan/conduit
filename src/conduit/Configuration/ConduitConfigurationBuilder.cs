using System.Linq;
using conduit.common;
using conduit.Exceptions.Handling;
using conduit.Helpers;
using conduit.Notifications;
using conduit.Pipes;
using conduit.Pipes.Stages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace conduit.Configuration;

/// <summary>
/// Provides a concrete implementation of <see cref="IConduitConfigurationBuilder"/> for configuring the Conduit system.
/// </summary>
public class ConduitConfigurationBuilder : IConduitConfigurationBuilder
{
    private readonly DefaultPipeConfiguration _defaultPipeConfiguration = new();
    private readonly List<ServiceDescriptor> _descriptors = new();
    private readonly List<Type> _valves = new();
    private readonly List<ServiceDescriptor> _outlets = new();
    private Type? _manifold;
    private readonly PipeConfigurationRegistry _pipeConfigurationRegistry = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="ConduitConfigurationBuilder"/> class.
    /// Wires in the default debug pre-/post-execution stages only when the log level is Debug — at any
    /// other level the logger already suppresses their output, so running them would only add
    /// pipe-execution overhead for a stage that writes nothing.
    /// </summary>
    /// <param name="environment">
    /// The environment used to read the configured log level. Defaults to <see cref="EnvironmentImpl"/>
    /// (reads the <c>LOG_LEVEL</c> environment variable) when not supplied.
    /// </param>
    public ConduitConfigurationBuilder(IEnvironment? environment = null)
    {
        environment ??= new EnvironmentImpl();
        if (environment.LogLevel != LoggingLevel.Debug) return;

        AddDefaultPreExecutionStage(typeof(DebugPreExecutionStage<,>));
        AddDefaultPostExecutionStage(typeof(DebugPostExecutionStage<,>));

        // Registered as open generics, the same way AddValidation registers ValidationStage<,>, so DI can
        // construct a debug stage for ANY (TRequest, TResponse) pair on demand — including pipes built via
        // RegisterPipe, which (unlike RegisterHandler's GetServiceDescriptorsForHandler) never registers a
        // closed DebugPreExecutionStage/DebugPostExecutionStage for its own pair.
        AddDescriptor(new ServiceDescriptor(typeof(DebugPreExecutionStage<,>), typeof(DebugPreExecutionStage<,>), ServiceLifetime.Transient));
        AddDescriptor(new ServiceDescriptor(typeof(DebugPostExecutionStage<,>), typeof(DebugPostExecutionStage<,>), ServiceLifetime.Transient));
    }

    /// <summary>
    /// Builds the Conduit configuration and registers all configured services.
    /// </summary>
    /// <param name="services">The service collection to add configured services to.</param>
    public void Build(IServiceCollection services)
    {
        services.AddRange(_descriptors.ToArray());
        // TryAdd: keep a lifetime the caller already chose for a valve, and register a valve used twice once.
        services.TryAdd(_valves.Select(valve => new ServiceDescriptor(valve, valve, ServiceLifetime.Transient)));
        // TryAddEnumerable: the same outlet for the same notification type registers, and runs, once (ADR-0027).
        services.TryAddEnumerable(_outlets);
        if (_manifold is not null) services.Replace(ServiceDescriptor.Singleton(typeof(IManifold), _manifold));
        services.AddSingleton(_defaultPipeConfiguration);

        _pipeConfigurationRegistry.Lock();
        services.AddSingleton<IPipeConfigurationRegistry>(_pipeConfigurationRegistry);
    }

    /// <summary>
    /// Adds a service descriptor to the configuration.
    /// </summary>
    /// <param name="descriptor">The service descriptor to add.</param>
    public void AddDescriptor(ServiceDescriptor descriptor)
        => _descriptors.Add(descriptor);

    /// <inheritdoc/>
    public bool HasDescriptor<TService>()
        => _descriptors.Any(d => d.ServiceType == typeof(TService));

    private void AddDescriptors(params ServiceDescriptor[] descriptors)
        => _descriptors.AddRange(descriptors);

    /// <inheritdoc/>
    public IConduitConfigurationBuilder RunExceptionActionsForAllExceptions()
    {
        _defaultPipeConfiguration.RunExceptionActionsForAllExceptions = true;
        return this;
    }

    /// <summary>
    /// Adds a pre-execution stage to be applied to all pipes by default.
    /// </summary>
    /// <param name="stage">The type of the pre-execution stage.</param>
    public void AddDefaultPreExecutionStage(Type stage)
        => _defaultPipeConfiguration.PreExecutionStages.Add(stage);

    /// <summary>
    /// Adds a post-execution stage to be applied to all pipes by default.
    /// </summary>
    /// <param name="stage">The type of the post-execution stage.</param>
    public void AddDefaultPostExecutionStage(Type stage)
        => _defaultPipeConfiguration.PostExecutionStages.Add(stage);

    /// <inheritdoc/>
    public IConduitConfigurationBuilder AddValve(Type valve)
    {
        // An open valve is closed positionally, so its own parameters must be IValve's (TRequest, TResponse), in order.
        var fits = valve.GetInterfaces().Any(i =>
            i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IValve<,>) &&
            (!valve.IsGenericTypeDefinition || i.GetGenericArguments().SequenceEqual(valve.GetGenericArguments())));
        if (!fits)
            throw new ArgumentException(
                $"{valve.Name} is not a valve Conduit can apply: it must implement IValve<TRequest, TResponse> and, " +
                "if it is an open generic type, take exactly two type parameters, (TRequest, TResponse) in that order.", nameof(valve));

        _defaultPipeConfiguration.Valves.Add(valve);
        _valves.Add(valve);
        return this;
    }

    /// <inheritdoc/>
    public IConduitConfigurationBuilder RegisterHandler<TRequest, TResponse, THandler>(Action<IHandlerRegistrationOptions>? configure = null)
        where TRequest : class, IRequest<TResponse>
        where TResponse : class
        where THandler : IRequestHandler<TRequest, TResponse>
    {
        var options = new HandlerRegistrationOptions();
        configure?.Invoke(options);

        _pipeConfigurationRegistry.Add<TRequest, TResponse>(new PipeDescriptor<TRequest, TResponse>());

        var defs = ReflectionHelper.GetServiceDescriptorsForHandler<TRequest, TResponse, THandler>(options.IsValidationExcluded);
        AddDescriptors(defs);
        return this;
    }

    /// <inheritdoc/>
    public IConduitConfigurationBuilder RegisterHandlersFromAssemblyContaining<TLocator>()
    {
        var types = ReflectionHelper.GetTypesFromAssembly<TLocator>(t => t == typeof(IRequestHandler));
        foreach (var t in types)
        {
            var handlerInterfaces = ReflectionHelper.ClosedInterfacesOf(
                t, i => i.GetGenericTypeDefinition() == typeof(IRequestHandler<,>));

            foreach (var handlerInterface in handlerInterfaces)
            {
                var request = handlerInterface.GetGenericArguments()[0];
                var response = handlerInterface.GetGenericArguments()[1];

                _pipeConfigurationRegistry.Add(new PipeDescriptor(request, response));
                AddDescriptors(ReflectionHelper.GetServiceDescriptorsForHandler(request, response, t));
            }
        }

        return this;
    }

    /// <inheritdoc/>
    public IConduitConfigurationBuilder RegisterExceptionHandlersFromAssemblyContaining<TLocator>()
    {
        // IOrderedExceptionParticipant is the shared base of all four handler/action interfaces, so one scan finds them all.
        AddDescriptors(ReflectionHelper.GetRegistrationsFromAssemblyContaining<TLocator, IOrderedExceptionParticipant>());
        return this;
    }

    /// <inheritdoc/>
    public IConduitConfigurationBuilder RegisterPipe<TRequest, TResponse>(Action<IConduitPipeBuilder<TRequest, TResponse>> configure)
        where TRequest : class, IRequest<TResponse>
        where TResponse : class
    {
        var builder = new ConduitPipeBuilder<TRequest, TResponse>();
        configure(builder);

        var pipeDef = builder.GetDescriptor();

        AddDescriptors(pipeDef.Stages.Select(s => s.Descriptor).ToArray());
        _valves.AddRange(pipeDef.Valves);

        var pipeServiceDescriptor = GetConfiguredPipeDescriptor<TRequest, TResponse>();
        _descriptors.Add(pipeServiceDescriptor);

        _pipeConfigurationRegistry.Add<TRequest, TResponse>(pipeDef);

        return this;
    }

    private static ServiceDescriptor GetConfiguredPipeDescriptor<TRequest, TResponse>()
        where TRequest : class, IRequest<TResponse>
        where TResponse : class
        => new (typeof(IPipe<TRequest, TResponse>), PipeFactory<TRequest, TResponse>, ServiceLifetime.Scoped);

    private static IPipe<TRequest, TResponse> PipeFactory<TRequest, TResponse>(IServiceProvider provider)
        where TRequest : class, IRequest<TResponse>
        where TResponse : class
    {
        var factory = provider.GetRequiredService<IPipeFactory>();
        return factory.Create<TRequest, TResponse>();
    }

    /// <inheritdoc/>
    public IConduitConfigurationBuilder RegisterPipesFromAssemblyContaining<TLocator>()
    {
        var descriptors = ReflectionHelper.GetRegistrationsFromAssemblyContaining<TLocator, IPipe>();
        foreach (var descriptor in descriptors)
        {
            var pair = descriptor.ServiceType.GetGenericArguments();
            _pipeConfigurationRegistry.Add(new PipeDescriptor(pair[0], pair[1]));
        }

        AddDescriptors(descriptors);
        return this;
    }

    /// <inheritdoc/>
    public IConduitConfigurationBuilder RegisterOutlet<TNotification, TOutlet>()
        where TNotification : INotification
        where TOutlet : class, IOutlet<TNotification>
    {
        _outlets.Add(ServiceDescriptor.Scoped(typeof(IOutlet<TNotification>), typeof(TOutlet)));
        return this;
    }

    /// <inheritdoc/>
    public IConduitConfigurationBuilder UseManifold<TManifold>() where TManifold : class, IManifold
    {
        _manifold = typeof(TManifold);
        return this;
    }

    /// <inheritdoc/>
    public IConduitConfigurationBuilder RegisterOutletsFromAssemblyContaining<TLocator>()
    {
        // Found by IOutlet<>'s definition, not a public non-generic root a class could implement on its own.
        static bool IsOutlet(Type i) => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IOutlet<>);
        foreach (var outlet in ReflectionHelper.GetTypesFromAssembly<TLocator>(IsOutlet))
            _outlets.AddRange(ReflectionHelper.ClosedInterfacesOf(outlet, IsOutlet).Select(s => ServiceDescriptor.Scoped(s, outlet)));
        return this;
    }
}
