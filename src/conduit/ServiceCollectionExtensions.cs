using conduit.common;
using conduit.Configuration;
using conduit.Exceptions;
using conduit.logging;
using conduit.Notifications;
using conduit.Pipes;
using Microsoft.Extensions.DependencyInjection;

namespace conduit;

/// <summary>
/// Provides extension methods for <see cref="IServiceCollection"/> to register Conduit services.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Adds the core Conduit services to the specified <see cref="IServiceCollection"/>.
    /// This overload registers default implementations for <see cref="IConduit"/>, <see cref="ILog"/>, and <see cref="IEnvironment"/>.
    /// </summary>
    /// <param name="logger">A logger instance to use, if not provided the default console logger will be used.</param>
    /// <param name="services">The <see cref="IServiceCollection"/> to add the services to.</param>
    /// <returns>The <see cref="IServiceCollection"/> so that additional calls can be chained.</returns>
    /// <exception cref="ConduitAlreadyRegisteredException">Conduit has already been added to <paramref name="services"/>.</exception>
    public static IServiceCollection AddConduit(this IServiceCollection services, ILog? logger = null)
    {
        // A second call would re-add the defaults over the first call's choices, such as its manifold (ADR-0028).
        // A private marker, not IConduit, so a caller's own IConduit registration isn't mistaken for Conduit.
        if (services.Any(d => d.ServiceType == typeof(ConduitAddedMarker)))
            throw new ConduitAlreadyRegisteredException();
        services.AddSingleton<ConduitAddedMarker>();
        services.AddTransient<IConduit, Conduit>();
        services.AddTransient<IPump, Conduit>();
        services.AddTransient<ISprinkler, Conduit>();
        services.AddSingleton<IStdConsole, StdConsole>();
        if(logger != null) services.AddSingleton(logger);
        else services.AddScoped<ILog, ConsoleLog>();
        services.AddSingleton<IEnvironment, EnvironmentImpl>();
        services.AddSingleton<IPipeConfigurationRegistry, PipeConfigurationRegistry>();
        services.AddTransient<IPipeFactory, PipeFactory>();
        services.AddSingleton<IManifold, SequentialManifold>();
        return services;
    }

    /// <summary>
    /// Adds the core Conduit services to the specified <see cref="IServiceCollection"/>
    /// and allows for custom configuration of the Conduit system.
    /// </summary>
    /// <param name="configure">An action to configure the <see cref="IConduitConfigurationBuilder"/>.</param>
    /// <param name="logger">A logger instance to use, if not provided the default console logger will be used.</param>
    /// <param name="services">The <see cref="IServiceCollection"/> to add the services to.</param>
    /// <returns>The <see cref="IServiceCollection"/> so that additional calls can be chained.</returns>
    /// <exception cref="ConduitAlreadyRegisteredException">Conduit has already been added to <paramref name="services"/>.</exception>
    public static IServiceCollection AddConduit(this IServiceCollection services, Action<IConduitConfigurationBuilder> configure,
        ILog? logger = null)
    {
        services.AddConduit(logger);
        var builder = new ConduitConfigurationBuilder();
        configure(builder);
        builder.Build(services);
        return services;
    }

    /// <summary>
    /// Adds a range of service descriptors to the <see cref="IServiceCollection"/>.
    /// </summary>
    /// <param name="defs">An array of <see cref="ServiceDescriptor"/> to add.</param>
    /// <param name="services">The <see cref="IServiceCollection"/> to add the services to.</param>
    /// <returns>The <see cref="IServiceCollection"/> so that additional calls can be chained.</returns>
    internal static IServiceCollection AddRange(this IServiceCollection services, params ServiceDescriptor[] defs)
    {
        foreach(var def in defs) services.Add(def);
        return services;
    }

    /// <summary>Records that <c>AddConduit</c> has run on a service collection.</summary>
    private sealed class ConduitAddedMarker;
}
