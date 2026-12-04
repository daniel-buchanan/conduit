using conduit.Pipes;

namespace conduit.Helpers;

/// <summary>
/// Shared logic for filtering and closing the default pre-/post-execution stage types, used by both
/// registration paths: <c>DefaultPipeConfiguration&lt;TRequest,TResponse,THandler&gt;</c> (RegisterHandler)
/// and <c>PipeFactory</c> (RegisterPipe).
/// </summary>
public static class StageMaterializer
{
    /// <summary>
    /// Whether a default stage type should be included, given whether the current pipe excludes validation.
    /// Skips any stage that implements <see cref="IValidationPipeStage"/> when <paramref name="excludeValidation"/> is true.
    /// </summary>
    public static bool IsIncluded(Type stageType, bool excludeValidation)
        => !excludeValidation || !typeof(IValidationPipeStage).IsAssignableFrom(stageType);

    /// <summary>
    /// The default stages that apply to one pipe, closed over its types, in order. Skips a stage that implements
    /// <see cref="IValidationPipeStage"/> when <paramref name="excludeValidation"/> is true, and an open generic
    /// stage whose generic constraints the pipe's types don't satisfy (e.g. <c>where TRequest : ICommand</c>), so
    /// a constrained default stage applies only to the pipes it fits instead of failing every other pipe's build.
    /// See ADR-0021.
    /// </summary>
    /// <param name="handler">The pipe's handler type, or <c>null</c> for a pipe registered with <c>RegisterPipe</c>.</param>
    /// <exception cref="InvalidOperationException">
    /// A stage doesn't take (TRequest, TResponse) or (TRequest, TResponse, THandler), or takes THandler on a pipe
    /// with no handler type.
    /// </exception>
    public static IEnumerable<Type> MaterializeAll(
        IEnumerable<Type> stageTypes, bool excludeValidation, Type request, Type response, Type? handler = null)
        => stageTypes
            .Where(t => IsIncluded(t, excludeValidation))
            .Select(t => TryMaterialize(t, request, response, handler))
            .OfType<Type>();

    /// <summary>
    /// The valves that wrap one pipe's handler, closed over its types, in order. Skips an open generic valve whose
    /// generic constraints the pipe's types don't satisfy, and a closed valve for another request/response pair
    /// (ADR-0026).
    /// </summary>
    public static IEnumerable<Type> MaterializeValves(IEnumerable<Type> valveTypes, Type request, Type response)
    {
        var fits = typeof(IValve<,>).MakeGenericType(request, response);
        return valveTypes
            .Select(t => TryMaterialize(t, request, response))
            .OfType<Type>()
            .Where(fits.IsAssignableFrom);
    }

    /// <summary>
    /// Closes an open generic stage type over the given request/response (and, for a 3-parameter stage,
    /// handler) types. Returns the type unchanged if it isn't an open generic type definition, and
    /// <c>null</c> if the types don't satisfy the stage's generic constraints.
    /// </summary>
    /// <exception cref="InvalidOperationException">See <see cref="MaterializeAll"/>.</exception>
    public static Type? TryMaterialize(Type stageType, Type request, Type response, Type? handler = null)
    {
        if (!stageType.IsGenericTypeDefinition) return stageType;
        Type[] closeOver = stageType.GetGenericArguments().Length switch
        {
            2 => [request, response],
            3 when handler is not null => [request, response, handler],
            3 => throw new InvalidOperationException(
                $"Default stage {stageType.Name} takes a handler type parameter, but a pipe registered with " +
                "RegisterPipe has no handler type to close it over. Give the stage two type parameters " +
                "(TRequest, TResponse) to apply it to every pipe."),
            var count => throw new InvalidOperationException(
                $"Default stage {stageType.Name} has {count} type parameters. An open generic default stage " +
                "must take (TRequest, TResponse) or (TRequest, TResponse, THandler)."),
        };
        try
        {
            return stageType.MakeGenericType(closeOver);
        }
        catch (ArgumentException)
        {
            // Arity and nulls are ruled out above, so this is MakeGenericType's signal for a constraint violation.
            return null;
        }
    }
}
