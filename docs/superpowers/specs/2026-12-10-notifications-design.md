# Notifications: publishing one event to many outlets

Roadmap #2 (notifications and publisher strategies), designed together with roadmap #8 (polymorphic dispatch) for notifications.

## Intent

Compatibility with MediatR 12.5.0, and nothing else. No application is waiting on this feature. Someone moving from MediatR should find `INotification`/`Publish` behaving the way they expect, under Conduit's names. Where MediatR's behaviour is clear, follow it rather than invent something. Where Conduit already deliberately diverges from MediatR (exception wrapping, ADR-0004), stay consistent with Conduit.

Research: `docs/research/mediatr-12.5.0-compatibility.md` §3.7, §3.11, §3.12.

## Goals

- Publish one notification to any number of handlers, including none.
- A handler written for a base type or interface also receives every notification derived from it. That includes a catch-all handler for `INotification` itself.
- A pluggable strategy for running the handlers: one after another (default), or all at once.
- Publishing with a compile-time type, and with a runtime-typed `object`, as push already supports.

## Non-goals

- Stages, valves and validation around notifications. MediatR's pipeline behaviours don't apply to notifications either.
- `IRequestExceptionHandler`/`IStageExceptionHandler` seeing outlet exceptions. MediatR's request exception handlers don't apply to notifications.
- Splitting `IConduit` into push-only and publish-only interfaces. That stays the roadmap #2 follow-on.
- Open-generic outlets (`LogOutlet<T> : IOutlet<T>`). The scan rejects them, as it does open-generic request handlers today. This joins roadmap #6.
- A synchronous base class like MediatR's `NotificationHandler<T>`. It's rarely used, and an outlet can return `Task.CompletedTask`.
- Polymorphic dispatch for requests and exception handlers (the rest of roadmap #8). Only notifications get it here.

## Anti-goals

- A notification path that reuses `Pipe`. Pipes are strictly one per request/response pair (`PipeAlreadyRegisteredException`), and bending that rule would break ADR-level guarantees about pushing.
- Vocabulary that collides with `Pipe`/`Stage` (CONTEXT.md, "Notification" entry).
- Failures that behave differently from push for no reason a porter would understand.

## Vocabulary

| MediatR | Conduit | Notes |
|---|---|---|
| `INotification` | `INotification` | Kept, like `IRequest`, so ported message types only change their `using`. |
| `INotificationHandler<TNotification>` | `IOutlet<TNotification>` | The user picked "outlet": flow from one conduit leaves through many outlets. |
| `IPublisher.Publish` | `IConduit.PublishAsync` | Alongside `PushAsync`: push goes to one handler, publish to many outlets. |
| `INotificationPublisher` | `IManifold` | User's choice. A manifold distributes one flow to many outlets. |
| `ForeachAwaitPublisher` | `SequentialManifold` | User's choice. The default. |
| `TaskWhenAllPublisher` | `ConcurrentManifold` | User's choice. |

`CONTEXT.md` gets entries for Notification (replacing the "not yet implemented" entry), Outlet and Manifold, each with an _Avoid_ line naming the MediatR term, as the Valve entry does.

## Approaches

How does an outlet for a base type find derived notifications?

1. **Decided at registration (MediatR's way).** Make `IOutlet<in TNotification>` contravariant. When the scan registers an outlet, also register it for every scanned notification type it can accept. This matches MediatR exactly, including a quirk: an `IOutlet<INotification>` only receives `OrderShipped` if some outlet for `OrderShipped` itself was scanned. It also only works through the scan, not for outlets registered by hand.
2. **Decided at publish time.** Each outlet is registered once, under its own closed interface. On publish, Conduit resolves outlets for the notification's type, then its base classes, then its interfaces. The type list is cached per notification type. This works for scanned and hand-registered outlets alike, with no quirk. Order is specific-first, while MediatR's is registration order.
3. **No base-type delivery.** Outlets receive only their exact type. This is the simplest, but it drops roadmap #8 and breaks ported catch-all handlers, so it fails the compatibility goal.

**Picked: 2** (user's choice). It covers everything MediatR users rely on, without the scan-only quirk. The different order only affects code that depends on registration order, which MediatR never promised.

## Design

### Contracts (`src/conduit`)

```csharp
public interface INotification;   // marker

public interface IOutlet<in TNotification> where TNotification : INotification
{
    Task HandleAsync(TNotification notification, CancellationToken cancellationToken);
}
```

`in` costs nothing and documents intent, but dispatch doesn't rely on it: Microsoft DI doesn't apply variance, and the publish-time walk does the work.

`INotification` doesn't extend `IBaseRequest`. A notification isn't a request and can't be pushed.

### Publishing (`IConduit`)

```csharp
Task PublishAsync<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
    where TNotification : INotification;

Task PublishObjectAsync(object notification, CancellationToken cancellationToken = default);
```

- `PublishAsync` dispatches on the notification's **runtime** type (`notification.GetType()`), not `TNotification`. That way, publishing an `OrderShipped` held in an `INotification` variable still reaches `IOutlet<OrderShipped>`, as in MediatR.
- `PublishObjectAsync` throws `ArgumentNullException` for null, and `ArgumentException` for an object that isn't an `INotification`. In both cases it faults the returned task, as `PushObjectAsync` does (ADR-0023).
- `PublishAsync` with a null notification throws `ArgumentNullException`, also through the task.
- Adding members to `IConduit` breaks any custom implementation, so the commit is `feat!` with a `BREAKING CHANGE:` footer.

### Finding outlets (approach 2)

For a notification of runtime type `T`, the **notification types** are:
1. `T` itself;
2. its base classes, nearest first, that implement `INotification`;
3. its interfaces that are `INotification` or extend it, `INotification` itself included, in the order `Type.GetInterfaces()` returns them. No order is promised among them.

For each notification type `N`, resolve `GetServices<IOutlet<N>>()` from the caller's scope (ADR-0017), in registration order. The outlets run in that combined order: most specific type first.

The list of notification types for each runtime type is cached, for example in a static `ConcurrentDictionary<Type, Type[]>`. Each publish still does one `GetServices` per notification type.

An outlet class implementing both `IOutlet<OrderShipped>` and `IOutlet<INotification>` runs twice for an `OrderShipped`, once through each interface, as in MediatR. There is no de-duplication. The walk itself never resolves the same registration twice, because each notification type is a different closed interface.

Zero outlets is not an error: publish completes without doing anything.

### Manifolds (strategies)

```csharp
public sealed record OutletRun(object Outlet, Func<CancellationToken, Task> RunAsync);

public interface IManifold
{
    Task DistributeAsync(IReadOnlyList<OutletRun> outlets, CancellationToken cancellationToken);
}
```

*Call:* each `OutletRun` carries the outlet instance and a delegate already bound to the notification, as MediatR's `NotificationHandlerExecutor` does. A custom manifold can then inspect or order outlets. It goes in now because adding it to `IManifold` later would be another breaking change.

- `SequentialManifold` (default): awaits each outlet in turn, and stops at the first exception.
- `ConcurrentManifold`: starts every outlet, then awaits them all.
- Configured with `config.UseManifold<TManifold>()`, registered as a singleton. Calling it again replaces the earlier choice.

### Failures

Decided with the user: MediatR's flow, with Conduit's wrapping (consistent with ADR-0004).

- An outlet exception is wrapped in a new `OutletFailedException : Exception, IPassthroughException`, with the original as `InnerException`. Its message names the outlet type and the notification type.
- An exception that already implements `IPassthroughException` (`ValidationFailedException`, `StageFailedException`, `ValidatorNotFoundException`, `OutletFailedException`) passes through unwrapped, exactly as on push (ADR-0004). This follows from "Conduit's wrapping": an outlet that pushes a request and fails validation must still surface `ValidationFailedException`, so `ConduitValidationExceptionHandler` still returns 400. No change to `conduit.aspnetcore.validation` is needed, beyond optionally mapping `OutletFailedException` to 500 like `StageFailedException` (builder's call).
- Sequential: the first failure stops the run, and later outlets don't run.
- Concurrent: every outlet runs to completion. If exactly one failed, the result is as for sequential. *Call:* if several failed, Conduit throws one `OutletFailedException` whose message says how many outlets failed and names the notification type, with an `AggregateException` of the original (unwrapped) exceptions as its inner exception. MediatR surfaces only the first, which silently loses the others. If several failed and any of them is an `IPassthroughException`, the first such exception passes through instead, so validation failures keep their meaning.
- Caller cancellation (an `OperationCanceledException` while the publish token is cancelled) passes through unwrapped, as for push (ADR-0018).
- Wrapping happens in the Conduit publish path, not in the manifold, so a custom manifold gets the same failure behaviour for free. *Builder's call* on the exact mechanism. For example, the bound delegate can wrap its own outlet's exception, and the publish path can turn several wrapped failures into one.

### Registration (`IConduitConfigurationBuilder`)

- `RegisterOutletsFromAssemblyContaining<TLocator>()` scans for concrete classes implementing one or more closed `IOutlet<>` interfaces. It registers each class once per closed interface, as **scoped**, matching the exception handler scan.
- *Call:* both registration paths skip an exact duplicate (same closed `IOutlet<>`, same implementation type), using `TryAddEnumerable` semantics when the configuration is built, as valves use `TryAdd`. Scanning an assembly twice, or scanning and also registering by hand, then can't make an outlet run twice by accident. Two *different* outlet classes for the same notification still both run. It throws `InvalidOperationException` on an open-generic outlet, as the handler scan does on open-generic handlers.
- `RegisterOutlet<TNotification, TOutlet>()` registers one outlet by hand, scoped.
- `UseManifold<TManifold>()` (above).
- New members on `IConduitConfigurationBuilder` break custom implementations (ADR-0007), which the same `BREAKING CHANGE:` footer covers.
- The handler scan (`RegisterHandlersFromAssemblyContaining`) doesn't pick up outlets. Conduit keeps one scan per kind, as it already does for handlers, exception handlers and pipes.

### Logging

The `Conduit` class has no logger today. *Builder's call* whether publish logs anything. If it does, follow the existing `ILog` usage: Debug for each outlet run, Error for failures.

## Documentation

- **ADR-0027:** notifications publish to outlets resolved by notification type at publish time. It covers the separate path from pipes, approach 2 and why approach 1 was rejected, the wrapped failures, and no stages, valves or exception handlers.
- **CONTEXT.md:** the Notification, Outlet and Manifold entries.
- **README:** a "Notifications" section after Valves, with an example outlet, a catch-all outlet, registration, and choosing a manifold.
- **ROADMAP.md:** remove #2 except its `IConduit`-split follow-on, which stays as its own entry. Narrow #8 to requests and exception handlers. Add open-generic outlets to #6.

## Tests

In `test/conduit.tests/Notifications/` (a new folder mirroring a new `src/conduit/Notifications/`). Each behaviour above gets a test through `IConduit`:
- zero outlets;
- one and many outlets;
- base-class and interface outlets, and a catch-all `INotification` outlet;
- specific-first order;
- dispatch by runtime type from an `INotification`-typed variable;
- an outlet with two interfaces running twice;
- sequential stopping at the first failure;
- concurrent running all, with single and aggregate failures;
- caller cancellation passing through unwrapped;
- `PublishObjectAsync`'s argument errors faulting the task;
- scan registration, and rejection of an open-generic outlet;
- a custom manifold.

## Left to the builder

- Internal structure: a dispatcher class versus methods on `Conduit`, and how the cache is held.
- The exact wrapping mechanism (above).
- Logging (above).
- Folder placement of the new types, within `src/conduit/Notifications/`.
