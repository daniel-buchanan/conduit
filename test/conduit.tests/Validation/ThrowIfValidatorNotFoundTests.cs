using conduit.logging;
using conduit.tests.Handlers;
using conduit.validation;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace conduit.tests.Validation;

public class ThrowIfValidatorNotFoundTests
{
    [Fact]
    public async Task ValidationStage_Should_Throw_When_No_Validator_Is_Registered_And_Configured_To_Throw()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddConduit(c =>
        {
            c.AddValidation(v => v.ThrowIfValidatorNotFound());
            c.RegisterHandler<TestRequest, TestResponse, TestRequestHandler>();
        }, new Mock<ILog>().Object);
        var conduit = services.BuildServiceProvider().GetRequiredService<IConduit>();

        // Act
        var exception = await Assert.ThrowsAsync<ValidatorNotFoundException>(
            () => conduit.PushAsync(new TestRequest { Message = "hello" }));

        // Assert
        Assert.Contains(nameof(TestRequest), exception.Message);
    }
}
