using conduit.Configuration;
using conduit.Exceptions;
using conduit.Helpers;
using conduit.logging;
using Microsoft.Extensions.DependencyInjection;

namespace conduit.Pipes;

/// <summary>
/// Provides a concrete implementation of <see cref="IPipeFactory"/> for creating pipe instances.
/// </summary>
/// <param name="serviceProvider">The service provider for resolving pipe stages.</param>
/// <param name="logger">The logger instance for debugging.</param>
/// <param name="pipeConfigurationRegistry">The registry containing pipe configurations.</param>
public class PipeFactory(
    IServiceProvider serviceProvider,
    ILog logger,
    IPipeConfigurationRegistry pipeConfigurationRegistry) : IPipeFactory
{
    /// <inheritdoc/>
    public IPipe<TRequest, TResponse> Create<TRequest, TResponse>()
        where TRequest : class, IRequest<TResponse>
        where TResponse : class
    {
        var config = pipeConfigurationRegistry.Get<TRequest, TResponse>();
        if (config is null) throw new PipeNotFoundException();

        var stages = BuildStages(config, typeof(TRequest), typeof(TResponse));
        var valves = StageMaterializer.MaterializeValves(
                serviceProvider.GetRequiredService<DefaultPipeConfiguration>().Valves, typeof(TRequest), typeof(TResponse))
            .Concat(config.Valves)
            .ToArray();
        var pipe = new BuildablePipe<TRequest, TResponse>(logger, serviceProvider, stages, valves);
        return pipe;
    }

    /// <summary>
    /// Builds the final stage-type array for a pipe, sandwiching the pipe's explicitly configured stages
    /// between the globally registered default pre- and post-execution stages, filtered and closed by
    /// <see cref="StageMaterializer.MaterializeAll"/>.
    /// </summary>
    private Type[] BuildStages(PipeDescriptor config, Type requestType, Type responseType)
    {
        var defaults = serviceProvider.GetRequiredService<DefaultPipeConfiguration>();

        var preStages = StageMaterializer.MaterializeAll(defaults.PreExecutionStages, config.ExcludeValidation, requestType, responseType);
        var explicitStages = config.Stages.Select(s => s.InterfaceType);
        var postStages = StageMaterializer.MaterializeAll(defaults.PostExecutionStages, config.ExcludeValidation, requestType, responseType);

        return preStages.Concat(explicitStages).Concat(postStages).ToArray();
    }
}
