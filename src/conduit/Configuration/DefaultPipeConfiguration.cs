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
    /// Skips any default stage that implements <see cref="IValidationPipeStage"/> when this registration excludes validation,
    /// and any open generic default stage whose constraints <typeparamref name="TRequest"/>/<typeparamref name="TResponse"/> don't satisfy.
    /// </summary>
    /// <returns>An array of stage types in execution order.</returns>
    public Type[] GetStages()
    {
        var all = new List<Type>();
        all.AddRange(configuration.PreExecutionStages.Where(IsIncluded).Select(MaterializeTypes).OfType<Type>());
        all.Add(typeof(THandler));
        all.AddRange(configuration.PostExecutionStages.Where(IsIncluded).Select(MaterializeTypes).OfType<Type>());
        return all.ToArray();
    }

    private bool IsIncluded(Type stageType)
        => StageMaterializer.IsIncluded(stageType, excludeValidation);

    private Type? MaterializeTypes(Type incoming)
        => StageMaterializer.Materialize(incoming, typeof(TRequest), typeof(TResponse), typeof(THandler));
}