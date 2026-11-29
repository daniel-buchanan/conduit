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
    /// Closes an open generic stage type over the given request/response (and, for a 3-parameter stage,
    /// handler) types. Returns the type unchanged if it isn't an open generic type definition, and
    /// <c>null</c> if the types don't satisfy the stage's generic constraints (e.g.
    /// <c>where TRequest : ICommand</c>), so a constrained default stage is skipped for pipes it doesn't
    /// apply to instead of failing the pipe build.
    /// </summary>
    public static Type? Materialize(Type stageType, Type request, Type response, Type? handler = null)
    {
        if (!stageType.IsGenericTypeDefinition) return stageType;
        var parameterCount = stageType.GetGenericArguments().Length;
        try
        {
            return parameterCount < 3
                ? stageType.MakeGenericType(request, response)
                : stageType.MakeGenericType(request, response, handler!);
        }
        catch (ArgumentException)
        {
            // MakeGenericType's documented signal for a constraint violation.
            return null;
        }
    }
}
