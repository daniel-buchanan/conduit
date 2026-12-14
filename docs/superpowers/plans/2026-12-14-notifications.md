# Notifications Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Publish one `INotification` to any number of `IOutlet<>`s, including outlets for its base classes and interfaces, run by a pluggable `IManifold`, for MediatR 12.5.0 compatibility.

**Architecture:** This is a separate path from pipes. `Conduit.PublishAsync` works out the notification's types (its runtime type, then its base classes, then its interfaces) and resolves `IOutlet<N>` for each from the caller's scope. It binds each outlet into an `OutletRun` that wraps that outlet's failures, and hands the list to the registered `IManifold`. Outlets register under their closed interfaces, de-duplicated at build time.

**Tech Stack:** C# (LangVersion latest, nullable on), `netstandard2.0;net10.0`, Microsoft.Extensions.DependencyInjection, xunit, FluentAssertions, Moq.

**Spec:** `docs/superpowers/specs/2026-12-10-notifications-design.md`

## Global Constraints

- The names are exactly `INotification`, `IOutlet<TNotification>`, `IManifold`, `SequentialManifold`, `ConcurrentManifold`, `OutletRun`, `OutletFailedException`, `PublishAsync`, `PublishObjectAsync`, `RegisterOutlet`, `RegisterOutletsFromAssemblyContaining` and `UseManifold`.
- Stages, valves, validation and the request/stage exception handlers never run on publish.
- Zero outlets is not an error.
- Outlets are registered as **scoped**. `IManifold` is registered as a **singleton**, with `SequentialManifold` as the default.
- `TreatWarningsAsErrors`: `dotnet build` must report 0 warnings on both TFMs.
- On this machine, run tests with `DOTNET_ROLL_FORWARD=Major dotnet test`. Only the .NET 11 runtime is installed.
- TDD per CLAUDE.md: every behaviour gets a test that has been run red before its code. Tests ship in the same commit. Use Conventional Commits with the scope `notifications`.
- `test/conduit.tests` folder: `Notifications/` (new), mirroring `src/conduit/Notifications/`.

## Review Focus

1. **Struct notification reaching an `IOutlet<INotification>`:** expected to be delivered (boxed), not an `InvalidCastException`. Tested in Task 2.
2. **Caller cancels during a concurrent publish:** expected an `OperationCanceledException`, not an `OutletFailedException` holding several cancellations. Tested in Task 4.
3. **An outlet that pushes a request and hits a Conduit exception** (`StageFailedException`/`ValidationFailedException`): the caller gets that exception unwrapped, so ASP.NET Core still maps it. Tested in Task 3.
4. **Nested publish:** an outlet publishes another notification whose outlet fails. The caller gets the inner `OutletFailedException` once, not double-wrapped. Tested in Task 3.
5. **An outlet that throws synchronously** (a non-`async` method throwing before it returns a `Task`): expected to be wrapped, and to stop a sequential run, exactly like an async fault. Tested in Task 3.

---

### Task 1: Publish to exact-type outlets

**Files:**
- Create: `src/conduit/INotification.cs`, `src/conduit/IOutlet.cs`
- Create: `src/conduit/Notifications/IManifold.cs` (`IManifold` and `OutletRun`), `src/conduit/Notifications/SequentialManifold.cs`
- Modify: `src/conduit/IConduit.cs`, `src/conduit/Conduit.cs`, `src/conduit/ServiceCollectionExtensions.cs`, `src/conduit/IConduitConfigurationBuilder.cs`, `src/conduit/Configuration/ConduitConfigurationBuilder.cs`
- Create: `docs/adr/0027-notifications-publish-to-outlets-found-by-notification-type.md`
- Modify: `CONTEXT.md`: replace the "Notification" entry, and add "Outlet" and "Manifold" entries, each with an _Avoid_ line naming the MediatR term.
- Test: `test/conduit.tests/Notifications/PublishTests.cs`

**Interfaces:**
- Produces, in namespace `conduit`:
  ```csharp
  public interface INotification;
  public interface IOutlet;                       // non-generic scan marker, like IPipe
  public interface IOutlet<in TNotification> : IOutlet where TNotification : INotification
  {
      Task HandleAsync(TNotification notification, CancellationToken cancellationToken);
  }
  ```
- Produces, in namespace `conduit.Notifications`:
  ```csharp
  public sealed record OutletRun(object Outlet, Func<CancellationToken, Task> RunAsync);
  public interface IManifold { Task DistributeAsync(IReadOnlyList<OutletRun> outlets, CancellationToken cancellationToken); }
  public sealed class SequentialManifold : IManifold   // awaits each RunAsync in list order
  ```
- Produces, on `IConduit`:
  ```csharp
  Task PublishAsync<TNotification>(TNotification notification, CancellationToken cancellationToken = default) where TNotification : INotification;
  Task PublishObjectAsync(object notification, CancellationToken cancellationToken = default);
  ```
- Produces, on `IConduitConfigurationBuilder`: `IConduitConfigurationBuilder RegisterOutlet<TNotification, TOutlet>() where TNotification : INotification where TOutlet : class, IOutlet<TNotification>;`

- [ ] **Step 1: Write the failing tests** in `PublishTests.cs`. Add a `Trace` singleton (a `List<string> Steps`) and a `Build(Action<IConduitConfigurationBuilder>)` helper that returns `IConduit` from a scope, as `ValveTests` does. Use `ValidateScopes = true`.
  - `PublishAsync_Should_Complete_When_No_Outlets_Are_Registered`: no exception.
  - `PublishAsync_Should_Run_Every_Outlet_For_The_Notification_In_Registration_Order`: two outlets A and B for `OrderShipped`; `Steps == ["A", "B"]`.
  - `PublishAsync_Should_Run_An_Outlet_Registered_Twice_Once`: `RegisterOutlet<OrderShipped, A>()` twice; `Steps == ["A"]`.
  - `PublishAsync_Should_Resolve_Outlets_From_The_Callers_Scope`: a scoped outlet records its own instance; publishing from two scopes records two different instances.
  - `PublishAsync_Should_Fault_The_Task_For_A_Null_Notification`: `PublishAsync<OrderShipped>(null!)` returns a task, and awaiting it throws `ArgumentNullException`. The call itself must not throw.
  - `PublishObjectAsync_Should_Fault_The_Task_For_An_Object_That_Is_Not_A_Notification`: `new object()`, so `ArgumentException`, through the task.
  - `PublishObjectAsync_Should_Fault_The_Task_For_A_Null_Notification`: `ArgumentNullException`, through the task.
  - `PublishObjectAsync_Should_Run_The_Outlets_For_The_Runtime_Type`: `PublishObjectAsync((object)new OrderShipped())`; `Steps == ["A"]`.
  - `PublishAsync_Should_Log_The_Publish_And_Each_Outlet_At_Debug`: keep the `Mock<ILog>` passed to `AddConduit`. Verify `Debug(It.Is<string>(m => m.Contains("OrderShipped") && m.Contains("2 outlet")))` once, and `Debug(It.Is<string>(m => m.Contains(nameof(A))))` once.

- [ ] **Step 2: Run and confirm red.** Run `DOTNET_ROLL_FORWARD=Major dotnet test --filter FullyQualifiedName~Notifications.PublishTests`. The first run fails to compile, because the types don't exist yet. Add the contracts, and `PublishAsync`/`PublishObjectAsync` bodies that throw `NotImplementedException`. Re-run, and confirm every test fails on `NotImplementedException`, except the zero-outlets test if it happens to pass. Then remove the stubs.

- [ ] **Step 3: Implement.**
  - **`Conduit`:** both public methods are `async` and delegate to one `private async Task PublishCoreAsync(object notification, CancellationToken)`.
    - It does the null and `INotification` checks first, so they fault the task.
    - It resolves `IManifold` from `provider`.
    - It builds one `OutletRun` per outlet from `provider.GetServices(typeof(IOutlet<>).MakeGenericType(type))`, where `type` is the runtime type. This task covers exact-type outlets only.
    - It calls `DistributeAsync`.
  - **Invoking an outlet:** an outlet comes back from the container as `object`, so it can't be called through `IOutlet<T>` with `T` known at compile time. Call it through a cached delegate per notification type `N`:
    ```csharp
    private static Task Run<N>(object outlet, object notification, CancellationToken ct)
        where N : INotification => ((IOutlet<N>)outlet).HandleAsync((N)notification, ct);
    // closed via MakeGenericMethod(N), CreateDelegate(typeof(Func<object, object, CancellationToken, Task>)), cached per N
    ```
    Use a delegate, not `MethodInfo.Invoke`. `Invoke` wraps exceptions in `TargetInvocationException`, which would break Task 3.
  - **Logging:** resolve `ILog` from `provider` (`GetRequiredService<ILog>()`) inside `PublishCoreAsync`, so `Conduit`'s public constructor doesn't change. Create a `publishId = Guid.NewGuid()`, matching the pipes' `[instanceId]` prefix.
    - At the start: `Debug($"[{publishId}] Publishing {type.GetGenericName()} to {count} outlet(s)")`.
    - In each `OutletRun.RunAsync`, before the call: `Debug($"[{publishId}] {outletType.GetGenericName()} :: Running outlet for {type.GetGenericName()}")`.
  - **`ServiceCollectionExtensions.AddConduit(services, logger)`:** add `services.AddSingleton<IManifold, SequentialManifold>()`.
  - **`RegisterOutlet`:** add `ServiceDescriptor.Scoped(typeof(IOutlet<TNotification>), typeof(TOutlet))` to a new `_outlets` list.
  - **`Build`:** call `services.TryAddEnumerable(_outlets)`. This de-duplicates exact (service, implementation) pairs, as the valves' `TryAdd` does.

- [ ] **Step 4: Write ADR-0027 and the `CONTEXT.md` entries.**
  - **ADR-0027** follows the existing ADR shape: a one-line decision title, then prose. It records:
    - a separate path from pipes, and why bending the one-pipe-per-pair rule was rejected;
    - publish-time resolution by notification type (approach 2), and why registration-time contravariant registration (approach 1) was rejected (the scan-only quirk);
    - failures wrapped in `OutletFailedException`, except `IPassthroughException`s and caller cancellation;
    - several concurrent failures becoming one `OutletFailedException` with an `AggregateException` inside;
    - no stages, valves, validation or exception handlers on publish;
    - de-duplication of exact registrations;
    - the `OutletRun` shape carrying the outlet instance.
  - **`CONTEXT.md`:** Notification, Outlet (_Avoid_: notification handler) and Manifold (_Avoid_: notification publisher, publisher).

- [ ] **Step 5: Verify.** Run `dotnet build`: 0 warnings, 0 errors. Then run `DOTNET_ROLL_FORWARD=Major dotnet test`: all tests pass.

- [ ] **Step 6: Commit** as `feat(notifications)!: publish a notification to its outlets`. The body explains why (roadmap #2, MediatR compatibility). Add the footer `BREAKING CHANGE: IConduit gains PublishAsync and PublishObjectAsync, and IConduitConfigurationBuilder gains RegisterOutlet; a custom implementation of either must add them.`

### Task 2: Base-class and interface outlets

**Files:**
- Create: `src/conduit/Notifications/NotificationTypes.cs`
- Modify: `src/conduit/Conduit.cs`
- Test: `test/conduit.tests/Notifications/PolymorphicPublishTests.cs`

**Interfaces:**
- Produces: `internal static class NotificationTypes { public static Type[] Of(Type notificationType); }`. It is cached in a `ConcurrentDictionary<Type, Type[]>` and returns:
  1. the type itself;
  2. its base classes, nearest first, that implement `INotification`;
  3. its interfaces assignable to `INotification`, `INotification` included, in `GetInterfaces()` order.
- Consumes: Task 1's `PublishCoreAsync` and its per-`N` delegate cache.

- [ ] **Step 1: Write the failing tests.** Use `ShipmentEvent : INotification`, `OrderShipped : ShipmentEvent, IAuditable` and `IAuditable : INotification`. Each outlet adds its name to `Trace`.
  - `PublishAsync_Should_Run_Outlets_For_A_Base_Class`: an outlet on `ShipmentEvent` runs for `OrderShipped`.
  - `PublishAsync_Should_Run_Outlets_For_An_Interface`: an outlet on `IAuditable` runs.
  - `PublishAsync_Should_Run_A_Catch_All_Outlet_For_Every_Notification`: an outlet on `INotification` runs.
  - `PublishAsync_Should_Run_The_Most_Specific_Outlets_First`: outlets registered as catch-all, base, exact (in that order); `Steps == ["exact", "base", "catch-all"]`.
  - `PublishAsync_Should_Dispatch_On_The_Runtime_Type`: `INotification n = new OrderShipped(); await PublishAsync(n)` runs the `OrderShipped` outlet.
  - `PublishAsync_Should_Run_An_Outlet_Once_Per_Interface_It_Implements`: one class implementing `IOutlet<OrderShipped>` and `IOutlet<INotification>`, registered for both; it runs twice.
  - `PublishAsync_Should_Deliver_A_Struct_Notification_To_A_Catch_All_Outlet` (Review Focus 1): `readonly struct Ping : INotification`; the catch-all outlet runs.

- [ ] **Step 2: Run and confirm red.** Run `DOTNET_ROLL_FORWARD=Major dotnet test --filter FullyQualifiedName~PolymorphicPublishTests`. Expected: the base, interface, catch-all, order, runtime-type, two-interface and struct tests fail, because only exact-type outlets run.

- [ ] **Step 3: Implement** `NotificationTypes.Of`. In `PublishCoreAsync`, loop over `NotificationTypes.Of(runtimeType)` and build `OutletRun`s level by level, using the per-`N` delegate for each level.

- [ ] **Step 4: Verify.** Run `dotnet build` (0 warnings) and `DOTNET_ROLL_FORWARD=Major dotnet test` (all pass).

- [ ] **Step 5: Commit** as `feat(notifications): deliver a notification to outlets for its base types`.

### Task 3: Outlet failures

**Files:**
- Create: `src/conduit/Exceptions/OutletFailedException.cs`
- Modify: `src/conduit/Conduit.cs`
- Test: `test/conduit.tests/Notifications/OutletFailureTests.cs`

**Interfaces:**
- Produces: `public class OutletFailedException : Exception, IPassthroughException`, with the same three constructors as `StageFailedException`.
  - Single-outlet message: `$"Outlet {outletType.GetGenericName()} failed for notification {notificationType.GetGenericName()}: {inner.Message}"`.
- Wrapping lives in the `OutletRun.RunAsync` that `Conduit` builds (an `async` lambda that `try`s the delegate call):
  - catch `Exception e` unless `e is IPassthroughException`, or `e is OperationCanceledException` while the **publish** token is cancelled;
  - rethrow as `OutletFailedException(message, e)`.
  - Log every caught outlet exception except caller cancellation, passthrough ones included: `Error($"[{publishId}] {outletType.GetGenericName()} :: Outlet failed for {type.GetGenericName()}", e)`. This mirrors `Pipe.ExecuteStage`, which logs at Error before deciding what to rethrow.

- [ ] **Step 1: Write the failing tests.**
  - `PublishAsync_Should_Wrap_An_Outlet_Exception_In_OutletFailedException`:
    - `InnerException` is the original `InvalidOperationException`;
    - the message contains the outlet's name and `OrderShipped`.
  - `PublishAsync_Should_Stop_At_The_First_Failing_Outlet`: outlets A (throws) and B; B never runs.
  - `PublishAsync_Should_Wrap_An_Outlet_That_Throws_Synchronously` (Review Focus 5): a non-`async` `HandleAsync` that `throw`s directly. It is wrapped, and the next outlet doesn't run.
  - `PublishAsync_Should_Pass_A_Conduit_Exception_Through_Unwrapped` (Review Focus 3): the outlet throws `new StageFailedException("inner")`; the caller gets that same instance.
  - `PublishAsync_Should_Not_Double_Wrap_A_Nested_Publish_Failure` (Review Focus 4): outlet X publishes `Inner`, whose outlet throws. The caller gets an `OutletFailedException` whose `InnerException` is the original exception.
  - `PublishAsync_Should_Let_Caller_Cancellation_Through_Unwrapped`: a cancelled token, and an outlet calling `ThrowIfCancellationRequested`; the caller gets `OperationCanceledException`.
  - `PublishAsync_Should_Log_An_Outlet_Failure_At_Error`: verify `Error(It.Is<string>(m => m.Contains(outletName) && m.Contains("OrderShipped")), originalException)` once.
  - `PublishAsync_Should_Not_Log_Caller_Cancellation_As_An_Error`: verify `Error(It.IsAny<string>(), It.IsAny<Exception>())` never.

- [ ] **Step 2: Run and confirm red.** Run `DOTNET_ROLL_FORWARD=Major dotnet test --filter FullyQualifiedName~OutletFailureTests`. Expected: the wrap and sync-throw tests fail, because the raw exception escapes. The others may pass already; note which.

- [ ] **Step 3: Implement** `OutletFailedException` and the wrapping lambda.

- [ ] **Step 4: Verify.** Run `dotnet build` and `DOTNET_ROLL_FORWARD=Major dotnet test`.

- [ ] **Step 5: Commit** as `feat(notifications): wrap an outlet's failure in OutletFailedException`.

### Task 4: Choosing a manifold, and running outlets concurrently

**Files:**
- Create: `src/conduit/Notifications/ConcurrentManifold.cs`
- Modify: `src/conduit/IConduitConfigurationBuilder.cs`, `src/conduit/Configuration/ConduitConfigurationBuilder.cs`, `src/conduit/Conduit.cs`, `src/conduit/Notifications/IManifold.cs` (XML doc: a manifold that runs outlets concurrently reports several failures as an `AggregateException` of them)
- Test: `test/conduit.tests/Notifications/ManifoldTests.cs`

**Interfaces:**
- Produces: `IConduitConfigurationBuilder UseManifold<TManifold>() where TManifold : class, IManifold;`. `Build` calls `services.Replace(ServiceDescriptor.Singleton(typeof(IManifold), typeof(TManifold)))` when it was called; the last call wins.
- Produces: `public sealed class ConcurrentManifold : IManifold`. It starts every `RunAsync`, then:
  ```csharp
  var all = Task.WhenAll(tasks);
  try { await all; } catch { throw all.Exception!; }   // every failure, not just the first
  ```
- `Conduit` handles the result of `DistributeAsync` as follows. When it throws an `AggregateException` `agg`, flatten it and apply, in order:
  1. if the publish token is cancelled and any inner exception is an `OperationCanceledException`, throw `new OperationCanceledException(token)`;
  2. if exactly one inner exception, rethrow it with `ExceptionDispatchInfo.Capture(...).Throw()`;
  3. if any inner exception is an `IPassthroughException` that is **not** an `OutletFailedException`, rethrow the first such;
  4. otherwise throw `new OutletFailedException($"{n} outlets failed for notification {type.GetGenericName()}", new AggregateException(originals))`, where `originals` are each inner exception's own `InnerException` when it is an `OutletFailedException`, and the exception itself otherwise.

- [ ] **Step 1: Write the failing tests.**
  - `UseManifold_Should_Replace_The_Default_Manifold`: a custom `RecordingManifold` records the `Outlet` types it received, then runs them; it saw `[typeof(A), typeof(B)]`.
  - `ConcurrentManifold_Should_Start_Every_Outlet_Before_Awaiting_Any`: two outlets that each wait on a shared `TaskCompletionSource` released only when both have started; the publish completes (with a timeout guard of 5 s).
  - `ConcurrentManifold_Should_Run_Every_Outlet_When_One_Fails`: A throws and B runs; the caller gets `OutletFailedException` with `InnerException` A's exception.
  - `ConcurrentManifold_Should_Report_Every_Failure`: A and B both throw. The message contains `"2 outlets failed"`, and `InnerException` is an `AggregateException` whose `InnerExceptions` are A's and B's originals.
  - `ConcurrentManifold_Should_Let_Caller_Cancellation_Through_Unwrapped` (Review Focus 2): both outlets observe a cancelled token; the caller gets `OperationCanceledException`, not `OutletFailedException`.

- [ ] **Step 2: Run and confirm red.** Run `DOTNET_ROLL_FORWARD=Major dotnet test --filter FullyQualifiedName~ManifoldTests`. Expected: compile failure, because `UseManifold`/`ConcurrentManifold` don't exist. Add stubs that throw `NotImplementedException`, and confirm the tests fail on that.

- [ ] **Step 3: Implement** `UseManifold`, `ConcurrentManifold` and the `AggregateException` handling in `Conduit`.

- [ ] **Step 4: Verify.** Run `dotnet build` and `DOTNET_ROLL_FORWARD=Major dotnet test`.

- [ ] **Step 5: Commit** as `feat(notifications)!: choose a manifold, and run outlets concurrently`, with the footer `BREAKING CHANGE: IConduitConfigurationBuilder gains UseManifold.`

### Task 5: Scanning for outlets; README and ROADMAP

**Files:**
- Modify: `src/conduit/IConduitConfigurationBuilder.cs`, `src/conduit/Configuration/ConduitConfigurationBuilder.cs`
- Modify: `README.md`: a "Notifications" section after "Valves", covering:
  - a notification and an outlet;
  - a catch-all `IOutlet<INotification>`;
  - `RegisterOutletsFromAssemblyContaining`;
  - `config.UseManifold<ConcurrentManifold>()`;
  - failures (`OutletFailedException`, Conduit exceptions unwrapped);
  - a link to ADR-0027.
- Modify: `ROADMAP.md`:
  - remove #2's main entry, keeping its `IConduit`-split follow-on as its own entry;
  - narrow #8 to requests and exception handlers;
  - add open-generic outlets to #6.
- Test: `test/conduit.tests/Configuration/RegisterOutletsFromAssemblyContainingTests.cs`

**Interfaces:**
- Produces: `IConduitConfigurationBuilder RegisterOutletsFromAssemblyContaining<TLocator>();`. It adds `ReflectionHelper.GetRegistrationsFromAssemblyContaining<TLocator, IOutlet>()` to `_outlets`, so they are de-duplicated with hand registrations at `Build`.
- An open-generic outlet is rejected by the existing `ClosedInterfacesOf` throw, already covered by `GetRegistrationsFromAssemblyContaining_Should_Throw_When_A_Discovered_Types_Generic_Arguments_Cannot_Be_Determined`. **Do not** put an open-generic outlet in the test assembly: every outlet scan of that assembly would throw.

- [ ] **Step 1: Write the failing tests.**
  - `Scanned_Outlets_Are_Registered_And_Run`: scan the test assembly, publish `ScannedNotification`; its outlet ran.
  - `Scanned_Outlets_Are_Registered_As_Scoped`: the `IOutlet<ScannedNotification>` descriptor's `Lifetime == Scoped`.
  - `Scanning_And_Registering_By_Hand_Runs_An_Outlet_Once`: scan plus `RegisterOutlet<ScannedNotification, ScannedOutlet>()`; it ran once.

- [ ] **Step 2: Run and confirm red.** Run `DOTNET_ROLL_FORWARD=Major dotnet test --filter FullyQualifiedName~RegisterOutletsFromAssemblyContainingTests`. Expected: compile failure on the missing method. Stub it, and confirm the tests fail.

- [ ] **Step 3: Implement** the scan. Then update `README.md` and `ROADMAP.md` as listed above.

- [ ] **Step 4: Verify.** Run `dotnet build` and `DOTNET_ROLL_FORWARD=Major dotnet test`.

- [ ] **Step 5: Commit** as `feat(notifications)!: scan an assembly for outlets`, with the footer `BREAKING CHANGE: IConduitConfigurationBuilder gains RegisterOutletsFromAssemblyContaining.` The body notes that it closes roadmap #2.
