using conduit.Exceptions;
using conduit.logging;
using conduit.validation;
using conduit.validation.Rules;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace conduit.tests.Validation;

public class ValueTypeResponseValidationTests
{
    public class CountRequest : IRequest<int>
    {
        public string? Name { get; set; }
    }

    public class CountHandler(ILog logger) : RequestHandler<CountRequest, int>(logger)
    {
        public override Task<int> HandleAsync(CountRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(1);
    }

    public class CountValidator : ModelValidator<CountRequest, int>
    {
        protected override void AddRules(IRuleBuilder<CountRequest> ruleBuilder)
            => ruleBuilder.Should(x => x.Name).NotBe().Null("Name is required.");
    }

    [Fact]
    public async Task PushAsync_Should_Validate_A_Request_With_A_Value_Type_Response()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddConduit(c =>
        {
            c.AddValidation(v => v.WithValidatorFor<CountRequest, int, CountValidator>());
            c.RegisterHandler<CountRequest, int, CountHandler>();
        }, new Mock<ILog>().Object);
        var conduit = services.BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<IConduit>();

        // Act
        var exception = await Assert.ThrowsAsync<ValidationFailedException>(() => conduit.PushAsync(new CountRequest()));

        // Assert
        Assert.Equal(nameof(CountRequest.Name), Assert.Single(exception.ValidationErrors).PropertyName);
    }
}
