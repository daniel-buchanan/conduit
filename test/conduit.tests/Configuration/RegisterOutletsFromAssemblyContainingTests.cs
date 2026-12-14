using System.Reflection;
using System.Reflection.Emit;
using conduit.logging;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace conduit.tests.Configuration;

// These tests check what the scan registered, rather than publishing: the test assembly holds catch-all outlets from
// other test classes whose dependencies only those classes register, and publishing would resolve them too.
public class RegisterOutletsFromAssemblyContainingTests
{
    public class ScannedNotification : INotification;

    public class ScannedOutlet : IOutlet<ScannedNotification>
    {
        public Task HandleAsync(ScannedNotification notification, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private static ServiceCollection Scan(Action<IConduitConfigurationBuilder>? alsoConfigure = null)
    {
        var services = new ServiceCollection();
        services.AddConduit(c =>
        {
            c.RegisterOutletsFromAssemblyContaining<RegisterOutletsFromAssemblyContainingTests>();
            alsoConfigure?.Invoke(c);
        }, new Mock<ILog>().Object);
        return services;
    }

    [Fact]
    public void Scanned_Outlets_Are_Registered_And_Resolvable()
    {
        // Arrange
        var provider = Scan().BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        // Act
        var outlets = provider.CreateScope().ServiceProvider.GetServices<IOutlet<ScannedNotification>>();

        // Assert
        Assert.IsType<ScannedOutlet>(Assert.Single(outlets));
    }

    [Fact]
    public void Scanned_Outlets_Are_Registered_As_Scoped()
    {
        // Act
        var services = Scan();

        // Assert
        var descriptor = Assert.Single(services, d => d.ServiceType == typeof(IOutlet<ScannedNotification>));
        Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
    }

    [Fact]
    public void Scanning_And_Registering_By_Hand_Registers_An_Outlet_Once()
    {
        // Act
        var services = Scan(c => c.RegisterOutlet<ScannedNotification, ScannedOutlet>());

        // Assert
        Assert.Single(services, d => d.ServiceType == typeof(IOutlet<ScannedNotification>));
    }

    [Fact]
    public void Scanning_Should_Reject_An_Open_Generic_Outlet()
    {
        // Arrange: OpenOutlet<TNotification> : IOutlet<TNotification> lives in its own assembly, because one in this
        // test assembly would make every outlet scan of it throw.
        var locator = EmitAssemblyWithOpenGenericOutlet();
        var scan = typeof(IConduitConfigurationBuilder)
            .GetMethod(nameof(IConduitConfigurationBuilder.RegisterOutletsFromAssemblyContaining))!
            .MakeGenericMethod(locator);

        // Act
        var act = () => new ServiceCollection().AddConduit(c => scan.Invoke(c, null), new Mock<ILog>().Object);

        // Assert: rejected when scanning, as an open-generic request handler is.
        var exception = Assert.Throws<TargetInvocationException>(act);
        var rejection = Assert.IsType<InvalidOperationException>(exception.InnerException);
        Assert.Contains("OpenOutlet", rejection.Message);
    }

    [Fact]
    public void An_Outlet_Should_Have_No_Non_Generic_Root_To_Implement_By_Mistake()
    {
        // A public non-generic root would let a class implement it alone, and the scan would then throw for it.
        Assert.Empty(typeof(IOutlet<>).GetInterfaces());
    }

    /// <summary>
    /// Emits an assembly holding a non-generic locator type and <c>OpenOutlet&lt;TNotification&gt;</c>, and returns
    /// the locator.
    /// </summary>
    private static Type EmitAssemblyWithOpenGenericOutlet()
    {
        var module = AssemblyBuilder
            .DefineDynamicAssembly(new AssemblyName("OpenOutletFixture"), AssemblyBuilderAccess.Run)
            .DefineDynamicModule("OpenOutletFixture");
        var locator = module.DefineType("Locator", TypeAttributes.Public | TypeAttributes.Class).CreateType();

        var outlet = module.DefineType("OpenOutlet`1", TypeAttributes.Public | TypeAttributes.Class);
        var notification = outlet.DefineGenericParameters("TNotification")[0];
        notification.SetInterfaceConstraints(typeof(INotification));
        var outletInterface = typeof(IOutlet<>).MakeGenericType(notification);
        outlet.AddInterfaceImplementation(outletInterface);
        outlet.DefineDefaultConstructor(MethodAttributes.Public);

        var handle = outlet.DefineMethod(
            nameof(IOutlet<INotification>.HandleAsync),
            MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.HideBySig | MethodAttributes.NewSlot | MethodAttributes.Final,
            typeof(Task), [notification, typeof(CancellationToken)]);
        var il = handle.GetILGenerator();
        il.Emit(OpCodes.Ldnull);
        il.Emit(OpCodes.Ret);
        outlet.DefineMethodOverride(handle, TypeBuilder.GetMethod(
            outletInterface, typeof(IOutlet<>).GetMethod(nameof(IOutlet<INotification>.HandleAsync))!));
        outlet.CreateType();

        return locator;
    }
}
