using conduit.Pipes;
using Xunit;

namespace conduit.tests.Pipes;

public class OptionalTests
{
    [Fact]
    public void None_HasNoValue()
    {
        Assert.False(Optional<int>.None.HasValue);
    }

    [Fact]
    public void Default_IsNone()
    {
        Assert.False(default(Optional<int>).HasValue);
    }

    [Fact]
    public void ImplicitConversion_FromDefaultStruct_HasValue()
    {
        Optional<int> optional = 0;

        Assert.True(optional.HasValue);
        Assert.Equal(0, optional.Value);
    }

    [Fact]
    public void ImplicitConversion_FromReference_HasValue()
    {
        Optional<string> optional = "pong";

        Assert.True(optional.HasValue);
        Assert.Equal("pong", optional.Value);
    }

    [Fact]
    public void ImplicitConversion_FromNullReference_IsNone()
    {
        Optional<string> optional = (string?)null;

        Assert.False(optional.HasValue);
    }

    [Fact]
    public void Value_OnNone_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => Optional<int>.None.Value);
    }
}
