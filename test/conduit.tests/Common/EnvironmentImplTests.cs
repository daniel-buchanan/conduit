using conduit.common;
using Xunit;

namespace conduit.tests.Common;

/// <summary>
/// Mutates real process environment variables, which every <see cref="EnvironmentImpl"/> in the test run
/// reads (e.g. the default <c>ConduitConfigurationBuilder</c>), so this collection runs on its own.
/// </summary>
[CollectionDefinition(nameof(ProcessEnvironmentCollection), DisableParallelization = true)]
public class ProcessEnvironmentCollection;

[Collection(nameof(ProcessEnvironmentCollection))]
public class EnvironmentImplTests
{
    private static void WithVariable(string name, string value, Action act)
    {
        var original = Environment.GetEnvironmentVariable(name);
        Environment.SetEnvironmentVariable(name, value);
        try { act(); }
        finally { Environment.SetEnvironmentVariable(name, original); }
    }

    [Fact]
    public void LogLevel_ReadsTheLogLevelVariablesValue()
        => WithVariable(EnvironmentImpl.LogLevelVariable, nameof(LoggingLevel.Debug),
            () => Assert.Equal(LoggingLevel.Debug, new EnvironmentImpl().LogLevel));

    [Fact]
    public void LogLevel_FallsBackToInfo_WhenValueIsNotALevel()
        => WithVariable(EnvironmentImpl.LogLevelVariable, "not-a-level",
            () => Assert.Equal(LoggingLevel.Info, new EnvironmentImpl().LogLevel));

    [Fact]
    public void Environment_ReadsTheEnvironmentVariablesValue()
        => WithVariable(EnvironmentImpl.EnvironmentNameVariable, nameof(EnvironmentName.Production),
            () => Assert.Equal(EnvironmentName.Production, new EnvironmentImpl().Environment));

    [Fact]
    public void GetEnvironmentVariables_ReturnsProcessVariables()
        => WithVariable("CONDUIT_TEST_VARIABLE", "expected",
            () => Assert.Contains(new KeyValuePair<string, string>("CONDUIT_TEST_VARIABLE", "expected"),
                new EnvironmentImpl().GetEnvironmentVariables()));
}
