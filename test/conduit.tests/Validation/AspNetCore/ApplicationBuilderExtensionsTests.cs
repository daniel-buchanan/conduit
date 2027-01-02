using System.IO;
using conduit.aspnetcore.validation;
using conduit.Exceptions;
using conduit.logging;
using conduit.Pipes.Stages;
using conduit.validation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace conduit.tests.Validation.AspNetCore;

public class ApplicationBuilderExtensionsTests
{
    [Fact]
    public async Task UseConduitValidation_Should_Add_The_Exception_Handler_To_The_Pipeline()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddSingleton(new Mock<ILog>().Object);
        var provider = services.BuildServiceProvider();
        var app = new ApplicationBuilder(provider);
        var validationResult = ValidationResult.WithFailure(new object(), [new ValidationError("Name", "Name is required.")]);

        // Act
        var returned = app.UseConduitValidation();
        app.Run(_ => throw new ValidationFailedException(validationResult));
        var context = new DefaultHttpContext { RequestServices = provider, Response = { Body = new MemoryStream() } };
        await app.Build()(context);

        // Assert
        Assert.Same(app, returned);
        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
    }
}
