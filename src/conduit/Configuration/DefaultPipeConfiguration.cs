using conduit.Helpers;
using conduit.Pipes;

namespace conduit.Configuration;

/// <summary>
/// Represents the default configuration for Conduit pipes, including pre- and post-execution stages.
/// </summary>
public class DefaultPipeConfiguration
{
    /// <summary>
    /// Gets the list of pre-execution stages that are applied to all pipes by default.
    /// </summary>
    public List<Type> PreExecutionStages { get; } = new();
    
    /// <summary>
    /// Gets the list of post-execution stages that are applied to all pipes by default.
    /// </summary>
    public List<Type> PostExecutionStages { get; } = new();

    /// <summary>
    /// Gets the list of valves that wrap the handler of every pipe they fit, outermost first (ADR-0026).
    /// </summary>
    public List<Type> Valves { get; } = new();

    /// <summary>
    /// Whether exception actions run for every caught exception, before the exception handlers. When false (the
    /// default), they run after the handlers, and only if none handled the exception (ADR-0022).
    /// </summary>
    public bool RunExceptionActionsForAllExceptions { get; set; }
}


/// <summary>
/// Represents the strongly-typed default configuration for a specific pipe with request and response types.
/// </summary>
/// <typeparam name="TRequest">The type of the request.</typeparam>
/// <typeparam name="TResponse">The type of the response.</typeparam>
/// <typeparam name="THandler">The type of the request handler.</typeparam>
/// <param name="configuration">The shared default pre/post-execution stage configuration.</param>
/// <param name="excludeValidation">Whether to skip default stages that implement <see cref="IValidationPipeStage"/>.</param>
public sealed class DefaultPipeConfiguration<TRequest, TResponse, THandler>(DefaultPipeConfiguration configuration, bool excludeValidation = false)
    where TRequest : class, IRequest<TResponse>
    where TResponse : class
    where THandler : IRequestHandler<TRequest, TResponse>
{
    /// <summary>
    /// Gets the complete list of stages for this pipe configuration, including pre-execution, handler, and post-execution stages.
    /// Default stages are filtered and closed by <see cref="StageMaterializer.MaterializeAll"/>.
    /// </summary>
    /// <returns>An array of stage types in execution order.</returns>
    public Type[] GetStages()
    {
        var all = new List<Type>();
        all.AddRange(Materialize(configuration.PreExecutionStages));
        all.Add(typeof(THandler));
        all.AddRange(Materialize(configuration.PostExecutionStages));
        return all.ToArray();
    }

    /// <summary>
    /// Gets the valves that wrap this pipe's handler, closed over its types, outermost first.
    /// </summary>
    /// <returns>An array of closed valve types.</returns>
    public Type[] GetValves()
        => StageMaterializer.MaterializeValves(configuration.Valves, typeof(TRequest), typeof(TResponse)).ToArray();

    private IEnumerable<Type> Materialize(IEnumerable<Type> stageTypes)
        => StageMaterializer.MaterializeAll(stageTypes, excludeValidation, typeof(TRequest), typeof(TResponse), typeof(THandler));
}