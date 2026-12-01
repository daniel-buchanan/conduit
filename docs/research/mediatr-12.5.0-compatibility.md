# Conduit vs. MediatR 12.5.0: feature parity and compatibility

## 1. Scope and sources

**Target.** MediatR **v12.5.0**, released 2025-04-01. Tag `v12.5.0` resolves to commit `8a64581e2570e7410c5f44835d9ea112beccbe6b` in `LuckyPennySoftware/MediatR` (checked with `gh api repos/LuckyPennySoftware/MediatR/git/ref/tags/v12.5.0`). It is the last Apache-2.0 release (`src/MediatR/MediatR.csproj:17`, `src/MediatR.Contracts/MediatR.Contracts.csproj:15`). v13.0.0 and later moved to RPL-1.5/commercial licensing and are out of scope. Nothing below judges Conduit against a feature added after 12.5.0.

**Why.** Conduit aims for feature parity with 12.5.0. A compatibility layer matching MediatR's API comes after that. This note supersedes `docs/research/mediatr-feature-gap.md` and `docs/research/mediatr-feature-gap-docs-check.md`, which compared against MediatR `main` (v15).

**Date checked.** 2026-12-01.

**Conduit revision.** Branch `docs/mediatr-12.5.0-compatibility` at `24a0e21`.

**Sources (primary only).**

- MediatR source at the tag. The full tree was listed with `gh api 'repos/LuckyPennySoftware/MediatR/git/trees/v12.5.0?recursive=1'`. Every file under `src/MediatR` and `src/MediatR.Contracts`, plus `README.md`, was downloaded from `https://raw.githubusercontent.com/LuckyPennySoftware/MediatR/v12.5.0/<path>` and read in full. Two test files were read for behavior evidence: `test/MediatR.Tests/MicrosoftExtensionsDI/PipelineTests.cs` and `test/MediatR.Tests/GenericTypeConstraintsTests.cs`.
- MediatR release notes for v12.0.0, 12.0.1, 12.1.0, 12.1.1, 12.2.0, 12.3.0, 12.4.0, 12.4.1 and 12.5.0 (`gh release view <tag> -R LuckyPennySoftware/MediatR`).
- The tag has no `docs/` folder. The wiki was not used. Behavior claims rest on source.
- Conduit: `src/`, `test/`, `README.md`, `CONTEXT.md`, `ROADMAP.md`, `docs/adr/*.md`, and the two old gap notes.

**Fetch failures.** None. Every file requested was fetched.

**Citation format.** `M:<path>:<lines>` is a MediatR path at tag v12.5.0. A bare `src/...` or `test/...` path is this repo. "By code reading" marks a claim from reading source that no test or run confirms.

## 2. Verdict summary

| # | Feature | Verdict | Reason |
|---|---|---|---|
| 1 | `IRequest<T>`, `IBaseRequest` | Parity | Same shape; `IBaseRequest` added by ADR-0024. |
| 2 | Void requests (`IRequest`, `IRequestHandler<T>`, `Send<TRequest>`) | Deliberate divergence (ADR-0024) | Void request is `IRequest<Unit>`; base class instead of a handler interface. |
| 3 | `Unit` | Parity (different mechanism) | Sealed class with `Value`; MediatR's is a struct with more members. |
| 4 | `IRequest<out TResponse>` covariance | Deliberate divergence (ADR-0024) | Conduit's `IRequest<T>` is invariant. |
| 5 | Value-type responses | Gap | `where TResult : class` throughout. |
| 6 | `IRequestHandler<TRequest,TResponse>` | Parity (different mechanism) | Handler is a `Stage`; practically needs the `RequestHandler<,>` base class. |
| 7 | Contravariant / polymorphic handler dispatch | Gap | All Conduit handler interfaces are invariant; lookup is by exact type. |
| 8 | `ISender.Send<TResponse>` | Parity | `IConduit.PushAsync`. |
| 9 | `ISender.Send(object)` | Deliberate divergence (ADR-0023) | `PushObjectAsync`, separate name, rejects ambiguous requests. |
| 10 | `ISender` / `IMediator` facade | Parity (different mechanism) | One `IConduit`; publish side absent (row 11). |
| 11 | Notifications (`INotification`, handlers, `Publish`) | Gap | No one-to-many dispatch; 1:1 pipes enforced. |
| 12 | `INotificationPublisher` strategies | Gap | Depends on row 11. |
| 13 | Streaming requests (`IStreamRequest`, `CreateStream`) | Gap | No `IAsyncEnumerable` anywhere in `src/`. |
| 14 | Stream pipeline behaviors | Gap | Depends on row 13. |
| 15 | `IPipelineBehavior` (onion, short-circuit, token swap) | Deliberate divergence (ADR-0002) + Gap | Flat stages; no wrap, no graceful short-circuit. |
| 16 | Open and constrained open generics for cross-cutting steps | Parity (different mechanism) | Open default stages; constrained ones skipped (ADR-0021). Behaviors themselves are row 15. |
| 17 | `IRequestPreProcessor` | Parity (different mechanism) | Default pre-execution stage. |
| 18 | `IRequestPostProcessor` | Gap | A post stage never receives the response. |
| 19 | `AutoRegisterRequestProcessors` | Gap | No scan for stages. |
| 20 | `IRequestExceptionHandler` | Parity (different mechanism) | Request + Stage handler pairs, `SetHandled` short-circuits (ADR-0016). |
| 21 | `IRequestExceptionAction` + `RequestExceptionActionProcessorStrategy` | Parity | Default and opt-in match (ADR-0022). |
| 22 | Exception handler matching and priority | Parity (different mechanism) | Hierarchy walk plus explicit `Order`, not proximity ranking. |
| 23 | Open-generic exception handlers/actions | Gap | Scan throws on generic types. |
| 24 | Propagation of unhandled exceptions | Deliberate divergence (ADR-0004) | Conduit wraps in `StageFailedException`. |
| 25 | Cancellation | Parity (different mechanism) | Token flows to every stage; per-step token swap is part of row 15. |
| 26 | `AddMediatR` + assembly scanning | Parity (different mechanism) | `AddConduit` + `Register*FromAssemblyContaining<T>()`. |
| 27 | Scan by `Assembly`/`Type`, several assemblies, `TypeEvaluator` | Gap | Only `<TLocator>` generic overloads, no filter. |
| 28 | Generic handlers (`RegisterGenericHandlers` + limits) | Gap | Scan rejects open generic handlers. |
| 29 | Mediator lifetime (`cfg.Lifetime`) | Deliberate divergence (ADR-0017) + Gap | `IConduit` fixed transient; singleton unworkable. |
| 30 | Handler lifetime | Parity (different mechanism) | Fixed in both: transient (MediatR) vs. scoped (Conduit). |
| 31 | Replaceable mediator (`MediatorImplementationType`, `Mediator` ctors) | Parity (different mechanism) | Re-register `IConduit` after `AddConduit`. |
| 32 | `MediatR.Contracts` package | Gap | Contracts live in core, which depends on DI abstractions. |
| 33 | Public plumbing (`Wrappers`, `ServiceRegistrar`, processor behavior classes) | Gap | No equivalents; low direct use. |

### Gaps, ranked

1. **Pipeline behaviors** (row 15). Large. The most-used MediatR extension point: wrap the handler, inspect the result, skip the handler without throwing, swap the token.
2. **Notifications and publisher strategies** (rows 11, 12). Large. No path for domain events at all.
3. **Streaming requests and stream behaviors** (rows 13, 14). Medium.
4. **Value-type responses** (row 5). Medium. Removing `class` is a breaking change across the public surface.
5. **Post-processors that read the response** (row 18). Medium. Post stages cannot see the response.
6. **Generic handlers** (row 28). Small to medium.
7. **Open-generic exception handlers/actions** (row 23). Small.
8. **Polymorphic dispatch** (row 7). Small now; part of the notifications design.
9. **Scan options** (rows 19, 27). Small.
10. **Singleton mediator lifetime** (row 29). Small.
11. **Contracts-only package** (row 32). Small.
12. **Public plumbing types** (row 33). Small.

## 3. Feature by feature

### 3.1 Request contracts: `IRequest<T>`, `IBaseRequest`

**MediatR 12.5.0.** `IRequest<out TResponse> : IBaseRequest`, `TResponse` unconstrained. `IBaseRequest` is an empty marker "for generic type constraints" (`M:src/MediatR.Contracts/IRequest.cs:12,17`). The types live in `MediatR.Contracts` 2.0.1 and are type-forwarded from `MediatR` (`M:src/MediatR/TypeForwardings.cs:4-8`).

**Conduit.** `IBaseRequest` (`src/conduit/IRequest.cs:7`) and `IRequest<TResult> : IBaseRequest where TResult : class` (`src/conduit/IRequest.cs:13`).

**Verdict.** Parity. Variance and the `class` constraint are separate rows (3.4, 3.5).

**Migration note.** Namespace `conduit`, not `MediatR`.

### 3.2 Void requests

**MediatR 12.5.0.** `IRequest : IBaseRequest` is a separate interface, not `IRequest<Unit>` (`M:src/MediatR.Contracts/IRequest.cs:6`). Its handler is `IRequestHandler<in TRequest> where TRequest : IRequest` returning `Task` (`M:src/MediatR/IRequestHandler.cs:27-37`). `ISender.Send<TRequest>(TRequest) where TRequest : IRequest` returns `Task` (`M:src/MediatR/ISender.cs:27-28`). Internally the void path still runs `IPipelineBehavior<TRequest, Unit>` and returns `Unit.Value` (`M:src/MediatR/Wrappers/RequestHandlerWrapper.cs:55-71`). The 12.0.0 release notes record the change ("Changing IRequest to just be a normal Task instead of Task<Unit>", PR #835).

**Conduit.** `IRequest : IRequest<Unit>` (`src/conduit/IRequest.cs:19`). Handlers derive from `RequestHandler<TRequest>` and implement `Task HandleAsync` (`src/conduit/RequestHandler.cs:52-76`). There is no `IRequestHandler<TRequest>` interface and no `Task`-returning push; `PushAsync` on a void request returns `Task<Unit?>` (ADR-0024).

**Verdict.** Deliberate divergence (ADR-0024). No capability is lost.

**Bridgeable by compat layer: yes** — a compat `IRequestHandler<TRequest>` can be adapted onto a `RequestHandler<TRequest>`, and a compat `Send<TRequest>` can await `PushAsync` and drop the `Unit`.

**Migration note.** Explicit registration names `Unit`: `RegisterHandler<TRequest, Unit, THandler>()`.

### 3.3 `Unit`

**MediatR 12.5.0.** `public readonly struct Unit : IEquatable<Unit>, IComparable<Unit>, IComparable` with `ref readonly Value`, `Task<Unit> Task`, equality operators and `ToString() == "()"` (`M:src/MediatR.Contracts/Unit.cs:9-96`).

**Conduit.** `public sealed class Unit` with `static readonly Unit Value` and a private constructor (`src/conduit/IRequest.cs:24-30`). It is a class because responses must be reference types.

**Verdict.** Parity (different mechanism).

**Migration note.** No `Unit.Task`, no equality/comparison members. `conduit.Unit` and `MediatR.Unit` clash by name when both packages are referenced (ADR-0024).

### 3.4 Covariance of `IRequest<out TResponse>`

**MediatR 12.5.0.** Covariant (`M:src/MediatR.Contracts/IRequest.cs:12`).

**Conduit.** Invariant, by decision: covariance would let `PushAsync<BaseResponse>(request)` compile and then fail with `PipeNotFoundException`, because lookup is by exact pair. `IBaseRequest` plus `PushObjectAsync` covers mixed-request collections (ADR-0024).

**Verdict.** Deliberate divergence (ADR-0024). Not marked Gap: the usual reason for covariance (one static type for mixed requests) is reachable through `IBaseRequest`.

**Bridgeable by compat layer: partly** — a compat `MediatR.IRequest<out TResponse>` cannot inherit Conduit's invariant `IRequest<TResponse>`. C# rejects a covariant type parameter used in an invariant base interface (CS1961). The compat layer must map types by adaptation, not inheritance. The same applies to every variant MediatR interface (handlers, processors, exception handlers).

### 3.5 Value-type responses

**MediatR 12.5.0.** `TResponse` is unconstrained everywhere (`M:src/MediatR.Contracts/IRequest.cs:12`, `M:src/MediatR/IRequestHandler.cs:11-12`).

**Conduit.** `where TResult : class` on `IRequest<TResult>` (`src/conduit/IRequest.cs:13`), repeated on `IConduit` (`src/conduit/IConduit.cs:20`), `IRequestHandler` (`src/conduit/IRequestHandler.cs:19`), `IPipe` (`src/conduit/Pipes/IPipe.cs:14`), `IPipeStage` (`src/conduit/Pipes/IPipeStage.cs:17`) and the exception interfaces. Tracked as ROADMAP #6.

**Verdict.** Gap (medium).

**Migration note.** `int`, `bool`, `Guid` responses need a wrapper class today.

### 3.6 Request handlers

**MediatR 12.5.0.** `IRequestHandler<in TRequest, TResponse> where TRequest : IRequest<TResponse>` with `Task<TResponse> Handle(TRequest, CancellationToken)` (`M:src/MediatR/IRequestHandler.cs:11-21`). No base class. A missing handler surfaces as `GetRequiredService`'s `InvalidOperationException` (`M:src/MediatR/Wrappers/RequestHandlerWrapper.cs:37`).

**Conduit.** `IRequestHandler<TRequest, TResponse> : IPipeStage<TRequest, TResponse>, IRequestHandler` with `HandleAsync` (`src/conduit/IRequestHandler.cs:16-28`). Because it extends `IPipeStage`, a direct implementer must also write `ExecuteAsync`; in practice handlers derive from `RequestHandler<TRequest, TResponse>(ILog)` (`src/conduit/RequestHandler.cs:14-43`). A missing pipe throws `PipeNotFoundException` (`src/conduit/Conduit.cs:96-97`).

**Verdict.** Parity (different mechanism).

**Migration note.** `Handle` → `HandleAsync`. Handler constructors take an `ILog`. Catch `PipeNotFoundException` instead of `InvalidOperationException`. Duplicate handlers for one pair throw `PipeAlreadyRegisteredException` at registration (`src/conduit/Pipes/PipeConfigurationRegistry.cs:45-47`); MediatR's scan keeps the first with `TryAddTransient` (`M:src/MediatR/Registration/ServiceRegistrar.cs:144-155`).

### 3.7 Contravariant and polymorphic dispatch

**MediatR 12.5.0.** Handler-side interfaces are contravariant in the request: `IRequestHandler<in TRequest,…>`, `INotificationHandler<in TNotification>`, `IRequestPreProcessor<in TRequest>`, `IRequestPostProcessor<in TRequest, in TResponse>`, `IRequestExceptionHandler<in TRequest, TResponse, in TException>`, `IRequestExceptionAction<in TRequest, in TException>`. Microsoft.Extensions.DependencyInjection does not apply variance itself. MediatR gets polymorphism from its scan: for each closed interface some scanned type implements, it registers every scanned concretion assignable to it, and `IsAssignableFrom` honors variance (`M:src/MediatR/Registration/ServiceRegistrar.cs:134-142, 327-333`). So an `INotificationHandler<INotification>` is registered for `Ping` only if some scanned type closes `INotificationHandler<Ping>` (by code reading).

**Conduit.** Every interface is invariant (`src/conduit/IRequestHandler.cs:16`, `src/conduit/Exceptions/Handling/IRequestExceptionHandler.cs:17`). The exception runner closes on exact `typeof(TRequest)` (`src/conduit/Pipes/ExceptionHandlerRunner.cs:85`).

**Verdict.** Gap (small). Most of the payoff is base-type notification handlers, which depend on row 3.11.

### 3.8 `ISender.Send<TResponse>`

**MediatR 12.5.0.** `Task<TResponse> Send<TResponse>(IRequest<TResponse>, CancellationToken = default)` (`M:src/MediatR/ISender.cs:19`). Throws `ArgumentNullException` on null (`M:src/MediatR/Mediator.cs:44-47`). Dispatches by `request.GetType()` through a static wrapper cache (`M:src/MediatR/Mediator.cs:49-56`).

**Conduit.** `Task<TResponse?> PushAsync<TResponse>(IRequest<TResponse>, CancellationToken = default) where TResponse : class` (`src/conduit/IConduit.cs:19-20`). Resolves `IPipe<requestType, TResponse>` from the caller's scope (`src/conduit/Conduit.cs:84-102`).

**Verdict.** Parity.

**Migration note.** `Send` → `PushAsync` (ADR-0001). Return type is nullable. A null request is not guarded: `request.GetType()` would throw `NullReferenceException` (`src/conduit/Conduit.cs:90`, by code reading).

### 3.9 `ISender.Send(object)`

**MediatR 12.5.0.** `Task<object?> Send(object, CancellationToken = default)` (`M:src/MediatR/ISender.cs:36`). Takes the first `IRequest<>` from `GetInterfaces()`, else falls back to void `IRequest`, else throws `ArgumentException` (`M:src/MediatR/Mediator.cs:84-107`).

**Conduit.** `Task<object?> PushObjectAsync(object, CancellationToken = default)` and `PushObjectWithDebugAsync` (`src/conduit/IConduit.cs:45,57`). Throws `ArgumentException` unless exactly one `IRequest<>` is implemented (`src/conduit/Conduit.cs:54-61`). A void request returns `Unit`.

**Verdict.** Deliberate divergence (ADR-0023). No capability lost.

**Bridgeable by compat layer: yes** — a compat `Send(object)` forwards to `PushObjectAsync`. A request implementing two `IRequest<>` throws where MediatR picked one; that is the only behavior difference.

### 3.10 `ISender` / `IMediator` facade

**MediatR 12.5.0.** `IMediator : ISender, IPublisher` with no members of its own (`M:src/MediatR/IMediator.cs:6`). `ISender` holds `Send`×3 and `CreateStream`×2 (`M:src/MediatR/ISender.cs:10-54`). All three are registered (`M:src/MediatR/Registration/ServiceRegistrar.cs:390-392`).

**Conduit.** One `IConduit` with `PushAsync`, `PushWithDebugAsync`, `PushObjectAsync`, `PushObjectWithDebugAsync` (`src/conduit/IConduit.cs:9-58`). The split is planned with notifications (ROADMAP #4 follow-on).

**Verdict.** Parity (different mechanism) for the send side. The publish side is row 3.11; streaming is row 3.13.

**Bridgeable by compat layer: yes** — compat `ISender`/`IPublisher`/`IMediator` can all sit over `IConduit` once the missing capabilities exist.

### 3.11 Notifications

**MediatR 12.5.0.**
- `INotification` marker (`M:src/MediatR.Contracts/INotification.cs:6`).
- `INotificationHandler<in TNotification> where TNotification : INotification` with `Task Handle(TNotification, CancellationToken)` (`M:src/MediatR/INotificationHandler.cs:10-19`).
- `NotificationHandler<TNotification>`, an abstract synchronous base with `protected abstract void Handle(TNotification)` (`M:src/MediatR/INotificationHandler.cs:25-40`).
- `IPublisher.Publish(object, …)` and `Publish<TNotification>(TNotification, …)` (`M:src/MediatR/IPublisher.cs:17,25-26`). `Publish(object)` throws `ArgumentException` for a non-`INotification` (`M:src/MediatR/Mediator.cs:124-130`).
- Handlers are resolved with `GetServices<INotificationHandler<TNotification>>()` and passed to the publisher as `NotificationHandlerExecutor` records (`M:src/MediatR/Wrappers/NotificationHandlerWrapper.cs:24-28`). No de-duplication: a handler registered twice runs twice.
- Zero handlers is not an error.
- `Mediator.PublishCore` is `protected virtual` (`M:src/MediatR/Mediator.cs:139-140`).
- The scan registers every concrete handler (`addIfAlreadyExists: true`) and open-generic handlers of matching arity (`M:src/MediatR/Registration/ServiceRegistrar.cs:49, 60-89`).

**Conduit.** None. `grep` for `INotification`, `Publish` and `IAsyncEnumerable` under `src/` finds nothing. One pipe per pair is enforced (`src/conduit/Pipes/PipeConfigurationRegistry.cs:45-47`). `CONTEXT.md:80-81` records Notification as "not yet implemented". ROADMAP #4.

**Verdict.** Gap (large).

### 3.12 `INotificationPublisher` strategies

**MediatR 12.5.0.** `INotificationPublisher.Publish(IEnumerable<NotificationHandlerExecutor>, INotification, CancellationToken)` (`M:src/MediatR/INotificationPublisher.cs:7-11`). Two implementations: `ForeachAwaitPublisher` awaits each handler in turn (`M:src/MediatR/NotificationPublishers/ForeachAwaitPublisher.cs:15-24`), and `TaskWhenAllPublisher` starts all and awaits `Task.WhenAll` (`M:src/MediatR/NotificationPublishers/TaskWhenAllPublisher.cs:18-28`). Configured by `NotificationPublisher` (instance, default `ForeachAwaitPublisher`) or `NotificationPublisherType` (overrides the instance, registered with `cfg.Lifetime`) (`M:src/MediatR/MicrosoftExtensionsDI/MediatrServiceConfiguration.cs:28,33`; `M:src/MediatR/Registration/ServiceRegistrar.cs:394-398`).

**Conduit.** None.

**Verdict.** Gap (part of the notifications gap).

### 3.13 Streaming requests

**MediatR 12.5.0.** `IStreamRequest<out TResponse>`, no `IBaseRequest` parent (`M:src/MediatR.Contracts/IStreamRequest.cs:7`). `IStreamRequestHandler<in TRequest, out TResponse>` returns `IAsyncEnumerable<TResponse>` (`M:src/MediatR/IStreamRequestHandler.cs:11-21`). `ISender.CreateStream<TResponse>(IStreamRequest<TResponse>, …)` and `CreateStream(object, …)` (`M:src/MediatR/ISender.cs:45,53`; `M:src/MediatR/Mediator.cs:155-199`). The token reaches the handler and is also applied with `WithCancellation` (`M:src/MediatR/Wrappers/StreamRequestHandlerWrapper.cs:37-61`). Stream wrappers are `internal`. The scan registers stream handlers with `TryAdd` semantics (`M:src/MediatR/Registration/ServiceRegistrar.cs:50`).

**Conduit.** None. ROADMAP #2.

**Verdict.** Gap (medium).

### 3.14 Stream pipeline behaviors

**MediatR 12.5.0.** `IStreamPipelineBehavior<in TRequest, TResponse> where TRequest : notnull` with `IAsyncEnumerable<TResponse> Handle(TRequest, StreamHandlerDelegate<TResponse>, CancellationToken)`; `delegate IAsyncEnumerable<TResponse> StreamHandlerDelegate<out TResponse>()` takes no token (`M:src/MediatR/IStreamPipelineBehavior.cs:12,20-30`). Composed outer-to-inner in registration order (`M:src/MediatR/Wrappers/StreamRequestHandlerWrapper.cs:45-55`). Registered by `AddStreamBehavior` (3 overloads) and `AddOpenStreamBehavior` (`M:src/MediatR/MicrosoftExtensionsDI/MediatrServiceConfiguration.cs:264-340`). At 12.5.0 `AddOpenBehavior` only accepts `IPipelineBehavior<,>` (line 211), and a test expects it to throw for a stream behavior (`M:test/MediatR.Tests/MicrosoftExtensionsDI/PipelineTests.cs:645-649`), despite the 12.1.0 note about PR #860.

**Conduit.** None.

**Verdict.** Gap (part of the streaming gap).

### 3.15 Pipeline behaviors

**MediatR 12.5.0.**
- `IPipelineBehavior<in TRequest, TResponse> where TRequest : notnull` with `Task<TResponse> Handle(TRequest, RequestHandlerDelegate<TResponse> next, CancellationToken)` (`M:src/MediatR/IPipelineBehavior.cs:20-30`).
- New in 12.5.0 (PR #1100): `delegate Task<TResponse> RequestHandlerDelegate<TResponse>(CancellationToken t = default)` (`M:src/MediatR/IPipelineBehavior.cs:12`). A behavior can pass a different token to the rest of the chain. `default` falls back to the caller's token (`M:src/MediatR/Wrappers/RequestHandlerWrapper.cs:37-44`).
- A behavior can run code before and after `next`, replace the result, or return without calling `next`.
- Composition: `GetServices<IPipelineBehavior<TRequest,TResponse>>().Reverse().Aggregate(...)`, so the first registered is outermost (`M:src/MediatR/Wrappers/RequestHandlerWrapper.cs:40-44`).
- Registration is explicit since 12.1.0, and order of registration is order of execution (12.1.0 release notes). `AddBehavior` has 4 overloads; `AddOpenBehavior`, `AddOpenBehaviors(IEnumerable<Type>, …)` and `AddOpenBehaviors(IEnumerable<OpenBehavior>)` (the last two new in 12.5.0, PR #1065) (`M:src/MediatR/MicrosoftExtensionsDI/MediatrServiceConfiguration.cs:146-255`; `M:src/MediatR/Entities/OpenBehavior.cs:9-53`).
- Fixed outer order: exception behaviors, then pre-processor behavior, then post-processor behavior, then user behaviors (`M:src/MediatR/Registration/ServiceRegistrar.cs:400-427`). Confirmed by `M:test/MediatR.Tests/MicrosoftExtensionsDI/PipelineTests.cs:600-616`.

**Conduit.** Stages run as a flat loop; a stage cannot call or skip "next" (`src/conduit/Pipes/BuildablePipe.cs:51-67`, ADR-0002). `IPipeStage.ExecuteAsync(Guid, TRequest, CancellationToken)` has no `next` (`src/conduit/Pipes/IPipeStage.cs:26-29`). The only early exit is an exception handler calling `SetHandled` (`src/conduit/Pipes/Pipe.cs:94-106`, ADR-0016). A pre stage can return a response (ADR-0005), but the handler still runs and its response replaces it. Every stage receives the push's token; no stage can change it for later stages (`src/conduit/Pipes/BuildablePipe.cs:53`). ROADMAP #3.

**Verdict.** Deliberate divergence (ADR-0002) **and Gap** (large). Unreachable: wrapping the handler (transactions, timing spans), reading the result in the same component that ran before the handler, skipping the handler without throwing (caching), and per-step token substitution (timeouts). A workaround for skipping exists but is a hack: a pre stage throws a private exception and an `IStageExceptionHandler` calls `SetHandled` with the cached value.

**Bridgeable by compat layer: partly** — the compat layer could register one Conduit handler stage per request that composes the MediatR behaviors around the MediatR handler itself. That reproduces onion semantics, but exceptions from behaviors would then count as handler exceptions (`IRequestExceptionHandler`, not `IStageExceptionHandler`), and Conduit's own default stages (validation, debug) would sit outside every behavior.

### 3.16 Open and constrained open generics for cross-cutting steps

**MediatR 12.5.0.** Open behaviors and processors are registered as open generic service descriptors (`M:src/MediatR/MicrosoftExtensionsDI/MediatrServiceConfiguration.cs:203-224, 405-426, 489-510`). A constrained open behavior (`where TResponse : Pong`) runs only for requests that satisfy it. MediatR has no code for this; Microsoft.Extensions.DependencyInjection skips the registration when resolving the enumerable. Evidence: `ConstrainedBehavior<,>` runs for `Ping` and not for `Zing` (`M:test/MediatR.Tests/MicrosoftExtensionsDI/PipelineTests.cs:138-156, 572-636`). Nested or extra type parameters (`OpenBehaviorClosingStrategy`) do **not** exist in 12.5.0; they came in 14.3.

**Conduit.** `AddDefaultPreExecutionStage(Type)`/`AddDefaultPostExecutionStage(Type)` accept open generics (`src/conduit/IConduitConfigurationBuilder.cs:30,37`). `StageMaterializer` closes them over `(TRequest, TResponse)` or `(TRequest, TResponse, THandler)` and skips a stage whose constraints fail (`src/conduit/Helpers/StageMaterializer.cs:44-68`, ADR-0021). The caller must register the open stage in DI with `AddDescriptor` (`test/conduit.tests/Pipes/ConstrainedDefaultStageTests.cs:88-89`). Order is registration order (`src/conduit/Configuration/DefaultPipeConfiguration.cs:47-54`).

**Verdict.** Parity (different mechanism) for pre/post placement. The behavior form is row 3.15.

**Migration note.** A closed, request-specific default stage is not filtered: `TryMaterialize` returns a non-generic stage unchanged (`src/conduit/Helpers/StageMaterializer.cs:46`), and `Pipe.ExecuteStage` casts the resolved stage to `IPipeStage<TRequest,TResponse>` outside its `try` (`src/conduit/Pipes/Pipe.cs:53`). By code reading, that cast would fail for every other pipe. MediatR's closed `AddRequestPreProcessor<IRequestPreProcessor<Ping>, PingPre>()` applies to `Ping` only. In Conduit, put a request-specific stage on that pipe with `RegisterPipe(...).AddStage<T>()`.

### 3.17 Pre-processors

**MediatR 12.5.0.** `IRequestPreProcessor<in TRequest> where TRequest : notnull` with `Task Process(TRequest, CancellationToken)` (`M:src/MediatR/Pipeline/IRequestPreProcessor.cs:10-19`). `RequestPreProcessorBehavior<,>` runs them all in registration order, then calls `next` (`M:src/MediatR/Pipeline/RequestPreProcessorBehavior.cs:12-29`). That behavior is added only when `RequestPreProcessorsToRegister` is non-empty (`M:src/MediatR/Registration/ServiceRegistrar.cs:412-416`). Registration: `AddRequestPreProcessor` (4 overloads) and `AddOpenRequestPreProcessor` (`M:src/MediatR/MicrosoftExtensionsDI/MediatrServiceConfiguration.cs:349-426`).

**Conduit.** A default pre-execution stage (row 3.16) or an explicit stage before `AddHandler` in `RegisterPipe` (`src/conduit/IConduitPipeBuilder.cs:19-34`).

**Verdict.** Parity (different mechanism).

**Migration note.** A pre stage implements `IPipeStage` (usually via `PipeStage<,>`) and returns a `StageResult`, typically `StageResult.WithIndeterminateResult` (`src/conduit/Pipes/Stages/DebugPreExecutionStage.cs`). An exception from a pre stage goes to `IStageExceptionHandler`, not `IRequestExceptionHandler`.

### 3.18 Post-processors

**MediatR 12.5.0.** `IRequestPostProcessor<in TRequest, in TResponse> where TRequest : notnull` with `Task Process(TRequest, TResponse, CancellationToken)` (`M:src/MediatR/Pipeline/IRequestPostProcessor.cs:11-21`). `RequestPostProcessorBehavior<,>` awaits `next`, then passes the response to each processor (`M:src/MediatR/Pipeline/RequestPostProcessorBehavior.cs:20-30`). They run only when the inner pipeline succeeds. Registration mirrors pre-processors (`M:src/MediatR/MicrosoftExtensionsDI/MediatrServiceConfiguration.cs:435-510`).

**Conduit.** Post-execution stages run after the handler (`src/conduit/Configuration/DefaultPipeConfiguration.cs:52`) and only if nothing earlier threw. But a stage receives only the request (`src/conduit/Pipes/IPipeStage.cs:26-29`; `src/conduit/Pipes/BuildablePipe.cs:53`). It can replace the response (ADR-0005) but cannot read it.

**Verdict.** Gap (medium). Post-processors that log, audit, cache or publish based on the response cannot be ported. `ROADMAP.md:42` lists pre/post-processors as "not gaps"; that holds for pre-processors only.

### 3.19 `AutoRegisterRequestProcessors`

**MediatR 12.5.0.** `bool AutoRegisterRequestProcessors` (default `false`, added 12.2.0) makes the scan register concrete and open-generic `IRequestPreProcessor<>`/`IRequestPostProcessor<,>` implementations (`M:src/MediatR/MicrosoftExtensionsDI/MediatrServiceConfiguration.cs:71`; `M:src/MediatR/Registration/ServiceRegistrar.cs:54-58, 67-71`). By code reading, the scan only adds the processor services. The behaviors that run them are added only when the explicit `RequestPre/PostProcessorsToRegister` lists are non-empty (`M:src/MediatR/Registration/ServiceRegistrar.cs:412-422`). So auto-registration alone may never run a processor. The 12.5.0 test asserts only that the processors resolve (`M:test/MediatR.Tests/MicrosoftExtensionsDI/PipelineTests.cs:852-876`).

**Conduit.** No scan for stages. Default stages are added one by one.

**Verdict.** Gap (small).

### 3.20 Exception handlers

**MediatR 12.5.0.**
- `IRequestExceptionHandler<in TRequest, TResponse, in TException> where TRequest : notnull where TException : Exception` with `Task Handle(TRequest, TException, RequestExceptionHandlerState<TResponse>, CancellationToken)` (`M:src/MediatR/Pipeline/IRequestExceptionHandler.cs:13-26`).
- `RequestExceptionHandlerState<TResponse>`: `Handled`, `Response`, `SetHandled(TResponse)` (`M:src/MediatR/Pipeline/RequestExceptionHandlerState.cs:7-28`).
- Run by `RequestExceptionProcessorBehavior<,>`, which wraps `next` in `try/catch` (`M:src/MediatR/Pipeline/RequestExceptionProcessorBehavior.cs:26-76`). It stops at the first handler that sets `Handled`. If none handles it, or `Response` is null, it rethrows with `throw;` (lines 58-74).
- The exception behaviors are registered first, so they are outermost. They catch exceptions from processors, user behaviors and the handler (`M:src/MediatR/Registration/ServiceRegistrar.cs:400-410`). They are added only if a handler or action implementation is registered at `AddMediatR` time (lines 435-450).

**Conduit.** `IRequestExceptionHandler<TRequest,TResponse,TException>` for handler-stage exceptions and `IStageExceptionHandler<TRequest,TResponse,TException>` for every other stage (`src/conduit/Exceptions/Handling/IRequestExceptionHandler.cs:17-27`, `IStageExceptionHandler.cs:18-28`). `ExceptionHandlerState<TResponse>.SetHandled` (`src/conduit/Exceptions/Handling/ExceptionHandlerState.cs:10-27`). The runner picks the pair by `failedStage is IRequestHandler` (`src/conduit/Pipes/ExceptionHandlerRunner.cs:28-30`). `SetHandled` stops the whole pipe (`src/conduit/Pipes/Pipe.cs:94-106`, `src/conduit/Pipes/BuildablePipe.cs:61-66`). Conduit's own exceptions (`IPassthroughException`) and caller cancellation bypass the runner (`src/conduit/Pipes/Pipe.cs:83-92`).

**Verdict.** Parity (different mechanism) (ADR-0016).

**Bridgeable by compat layer: yes** — a compat `IRequestExceptionHandler` adapter registers under both Conduit pairs to cover what MediatR's outermost behavior catches. Not bridgeable: `ValidationFailedException` and the other passthrough types never reach a handler, whereas a MediatR validation behavior's exception does.

**Migration note.** `Handle` → `HandleAsync`. Every handler must implement `int Order` (`src/conduit/Exceptions/Handling/IOrderedExceptionParticipant.cs:14`).

### 3.21 Exception actions and `RequestExceptionActionProcessorStrategy`

**MediatR 12.5.0.** `IRequestExceptionAction<in TRequest, in TException>` with `Task Execute(TRequest, TException, CancellationToken)` (`M:src/MediatR/Pipeline/IRequestExceptionAction.cs:12-24`). `RequestExceptionActionProcessorBehavior` runs every matching action, then `throw;` (`M:src/MediatR/Pipeline/RequestExceptionActionProcessorBehavior.cs:26-59`). An action that throws replaces the exception (lines 50-54). `RequestExceptionActionProcessorStrategy { ApplyForUnhandledExceptions, ApplyForAllExceptions }`, default `ApplyForUnhandledExceptions` (`M:src/MediatR/MicrosoftExtensionsDI/RequestExceptionActionProcessorStrategy.cs:3-7`; `MediatrServiceConfiguration.cs:43-44`). The strategy only flips registration order of the two behaviors (`M:src/MediatR/Registration/ServiceRegistrar.cs:401-410`). Under the default, actions see only what escapes the handlers, including an exception a handler throws.

**Conduit.** Same default: handlers first, actions only if none handled, and a handler-thrown exception is what actions see (`src/conduit/Pipes/ExceptionHandlerRunner.cs:38-52`). `RunExceptionActionsForAllExceptions()` is the opt-in (`src/conduit/IConduitConfigurationBuilder.cs:77`; `ExceptionHandlerRunner.cs:32-36`).

**Verdict.** Parity (ADR-0022 aligns the default with 12.5.0).

**Migration note.** `Execute` → `ExecuteAsync`; `Order` required.

### 3.22 Exception handler matching and priority

**MediatR 12.5.0.** Walks the exception type up to `Exception`, most derived first (`M:src/MediatR/Pipeline/RequestExceptionProcessorBehavior.cs:77-84`). For each type it resolves `IEnumerable<IRequestExceptionHandler<TRequest,TResponse,TEx>>` and orders it with `HandlersOrderer.Prioritize` (lines 86-95). `Prioritize` drops a handler whose subclass is also registered, then sorts by proximity to the request: same assembly first, then namespace prefix, then location length (`M:src/MediatR/Internal/HandlersOrderer.cs:9-49`; `M:src/MediatR/Internal/ObjectDetails.cs:31-144`). Handlers are de-duplicated by concrete type across ancestors (`RequestExceptionProcessorBehavior.cs:40-41`). Actions follow the same rules.

**Conduit.** Gathers participants for every ancestor, most derived first, then stable-sorts by `Order` (`src/conduit/Pipes/ExceptionHandlerRunner.cs:80-90, 105-114`). A lower-`Order` handler for `Exception` beats one for `ArgumentException`. No subclass-override rule and no de-duplication.

**Verdict.** Parity (different mechanism).

**Bridgeable by compat layer: yes** — the adapter can derive `Order` from exception-type depth to reproduce most-specific-first. Proximity ranking and subclass override would need extra logic in the adapter.

### 3.23 Open-generic exception handlers and actions

**MediatR 12.5.0.** The scan registers concrete open-generic implementations of `IRequestExceptionHandler<,,>` and `IRequestExceptionAction<,>` whose arity matches the interface, with `AddTransient(openInterface, openType)` (`M:src/MediatR/Registration/ServiceRegistrar.cs:60-89`; README "This also registers open generic implementations for…"). This works regardless of `RegisterGenericHandlers`. By code reading, closed forms over different exception types are different concrete types, so the de-duplication in 3.22 does not collapse them; an open-generic action may run once per exception ancestor.

**Conduit.** `RegisterExceptionHandlersFromAssemblyContaining` throws `InvalidOperationException` on a generic type (`src/conduit/IConduitConfigurationBuilder.cs:66-70`; `src/conduit/Helpers/ReflectionHelper.cs:53-66`). Manual `AddDescriptor` of an open generic is untested.

**Verdict.** Gap (small).

### 3.24 Propagation of unhandled exceptions

**MediatR 12.5.0.** The handler's exception propagates unchanged. The exception behaviors rethrow with `throw;`, and reflection wrappers are unwrapped with `ExceptionDispatchInfo` (`M:src/MediatR/Pipeline/RequestExceptionProcessorBehavior.cs:52-56,64-72`).

**Conduit.** Any unexpected stage exception becomes `StageFailedException` with the original as `InnerException` (`src/conduit/Pipes/Pipe.cs:97-100, 112-122`, ADR-0004). Exempt: `IPassthroughException` types and `OperationCanceledException` when the caller's token is cancelled (ADR-0018).

**Verdict.** Deliberate divergence (ADR-0004). The original exception stays reachable through `InnerException`.

**Bridgeable by compat layer: yes** — compat `Send` can catch `StageFailedException` and rethrow `InnerException` with `ExceptionDispatchInfo.Capture(...).Throw()`.

**Migration note.** `catch (MyDomainException)` around a push stops matching unless the compat layer unwraps.

### 3.25 Cancellation

**MediatR 12.5.0.** Every `Send`, `Publish` and `CreateStream` takes an optional token. It reaches handlers, behaviors, processors, exception handlers and actions. Behaviors may substitute a token for the rest of the chain (3.15). `OperationCanceledException` gets no special treatment.

**Conduit.** Every push takes an optional token. It reaches every stage (`src/conduit/Pipes/BuildablePipe.cs:53`) and every exception participant (`src/conduit/Pipes/ExceptionHandlerRunner.cs:59,69`). Caller cancellation passes through unwrapped and skips exception handlers (`src/conduit/Pipes/Pipe.cs:83-86`, ADR-0018).

**Verdict.** Parity (different mechanism). Token substitution is counted in the behaviors gap (3.15).

### 3.26 `AddMediatR` and assembly scanning

**MediatR 12.5.0.** `AddMediatR(Action<MediatRServiceConfiguration>)` and `AddMediatR(MediatRServiceConfiguration)` (`M:src/MediatR/MicrosoftExtensionsDI/ServiceCollectionExtensions.cs:26-57`). Throws `ArgumentException` if no assembly was added (lines 45-48). One scan covers `IRequestHandler<,>`, `IRequestHandler<>`, `INotificationHandler<>`, `IStreamRequestHandler<,>`, `IRequestExceptionHandler<,,>`, `IRequestExceptionAction<,>`, and optionally processors (`M:src/MediatR/Registration/ServiceRegistrar.cs:42-90`). Behaviors are never scanned (12.1.0 release notes). The 12.5.0 README's registration list matches (`M:README.md:58-74`).

**Conduit.** `AddConduit(Action<IConduitConfigurationBuilder>, ILog? = null)` (`src/conduit/ServiceCollectionExtensions.cs:41-49`). `RegisterHandlersFromAssemblyContaining<T>()` registers one pipe per closed `IRequestHandler<,>` (`src/conduit/Configuration/ConduitConfigurationBuilder.cs:111-130`). `RegisterExceptionHandlersFromAssemblyContaining<T>()` registers all four exception interfaces (`ConduitConfigurationBuilder.cs:133-138`). `RegisterPipesFromAssemblyContaining<T>()` registers custom `IPipe` types (`ConduitConfigurationBuilder.cs:174-185`). ADR-0020.

**Verdict.** Parity (different mechanism).

**Migration note.** One MediatR call becomes two Conduit calls (handlers, exception handlers). Conduit does not require a scan.

### 3.27 Scan inputs and `TypeEvaluator`

**MediatR 12.5.0.** `RegisterServicesFromAssemblyContaining<T>()`, `RegisterServicesFromAssemblyContaining(Type)`, `RegisterServicesFromAssembly(Assembly)`, `RegisterServicesFromAssemblies(params Assembly[])`; duplicates removed with `Distinct()` (`M:src/MediatR/MicrosoftExtensionsDI/MediatrServiceConfiguration.cs:103-137`; `ServiceRegistrar.cs:45`). `Func<Type,bool> TypeEvaluator` filters every scanned type (`MediatrServiceConfiguration.cs:18`; `ServiceRegistrar.cs:82,108`).

**Conduit.** Generic `<TLocator>` overloads only, one assembly per call, no filter (`src/conduit/IConduitConfigurationBuilder.cs:57,70,96`). ADR-0020 describes a future lambda selector. Scanning an `Assembly` value (a loaded plugin) needs reflection to close the generic method.

**Verdict.** Gap (small).

### 3.28 Generic handlers

**MediatR 12.5.0.** `RegisterGenericHandlers` (default `false`; added 12.3.0, opt-in since 12.4.1) lets the scan register open-generic request handlers (`M:src/MediatR/MicrosoftExtensionsDI/MediatrServiceConfiguration.cs:96`; `ServiceRegistrar.cs:106`). For each, it finds scanned types that satisfy each type parameter's constraints and registers every closed combination (`ServiceRegistrar.cs:225-315`). Limits: `MaxGenericTypeParameters` (10), `MaxTypesClosing` (100), `MaxGenericTypeRegistrations` (125000), `RegistrationTimeout` (15000 ms) (`MediatrServiceConfiguration.cs:76-91`). They are copied into static fields (`ServiceRegistrar.cs:14-25`), so they are process-global. The XML docs say 0 disables each limit. By code reading, `MaxGenericTypeRegistrations` is only checked when `MaxGenericTypeParameters > 0` (`ServiceRegistrar.cs:271`), and `RegistrationTimeout = 0` goes straight to `new CancellationTokenSource(0)` (line 29). Not run.

**Conduit.** `RegisterHandlersFromAssemblyContaining` throws on an open generic type (`src/conduit/Helpers/ReflectionHelper.cs:53-66`). A closed form can be registered by hand: `RegisterHandler<Ping, Pong, GenericHandler<Ping, Pong>>()`.

**Verdict.** Gap (small to medium).

### 3.29 Mediator lifetime

**MediatR 12.5.0.** `ServiceLifetime Lifetime` (default `Transient`) applies to `IMediator`, `ISender`, `IPublisher`, and a type-registered `INotificationPublisher` (`M:src/MediatR/MicrosoftExtensionsDI/MediatrServiceConfiguration.cs:38`; `ServiceRegistrar.cs:390-396`). With `Singleton`, `Mediator` holds the root provider and still works, because handlers are transient.

**Conduit.** `IConduit` is always transient and resolves from the caller's scope (`src/conduit/ServiceCollectionExtensions.cs:23`, ADR-0017). Pipes and handlers are scoped (`src/conduit/Configuration/ConduitConfigurationBuilder.cs:163`; `src/conduit/Helpers/ReflectionHelper.cs:87-90`). A singleton `IConduit` would resolve scoped services from the root, which ADR-0017 rejects.

**Verdict.** Deliberate divergence (ADR-0017) **and Gap** (small) for `Lifetime = Singleton`.

**Bridgeable by compat layer: partly** — `Transient` and `Scoped` map cleanly. `Singleton` cannot without changing handler lifetimes.

### 3.30 Handler, behavior and processor lifetimes

**MediatR 12.5.0.** Scanned handlers, notification handlers, stream handlers and exception participants are always transient (`AddTransient`/`TryAddTransient`, `M:src/MediatR/Registration/ServiceRegistrar.cs:87,141,153,313`). Behaviors and processors take a per-call `ServiceLifetime` (default `Transient`). The built-in processor and exception behaviors are transient (`ServiceRegistrar.cs:414,420,448`).

**Conduit.** Handlers, pipes and exception participants are scoped (`src/conduit/Helpers/ReflectionHelper.cs:41,87-90`). A default stage's lifetime is whatever the caller passes to `AddDescriptor`. `RegisterPipe` stages are transient (`src/conduit/Configuration/StageDescriptor.cs:14`); the builder exposes no lifetime parameter.

**Verdict.** Parity (different mechanism). Neither library lets you configure handler lifetime.

**Migration note.** A stateful handler is reused if the same scope pushes twice.

### 3.31 Replaceable mediator

**MediatR 12.5.0.** `Type MediatorImplementationType` (default `typeof(Mediator)`) (`M:src/MediatR/MicrosoftExtensionsDI/MediatrServiceConfiguration.cs:23`). Registration uses `TryAdd`, so an earlier registration wins (`ServiceRegistrar.cs:389-392`). `Mediator` has public constructors `(IServiceProvider)` and `(IServiceProvider, INotificationPublisher)` (`M:src/MediatR/Mediator.cs:28-40`).

**Conduit.** `Conduit(IServiceProvider)` is public (`src/conduit/Conduit.cs:13`). `AddConduit` uses `AddTransient`, so a later registration wins.

**Verdict.** Parity (different mechanism).

**Migration note.** Register a custom `IConduit` after `AddConduit`, not before.

### 3.32 `MediatR.Contracts`

**MediatR 12.5.0.** `MediatR.Contracts` 2.0.1, `netstandard2.0`, no package dependencies besides SourceLink. Contains `IRequest`, `IRequest<T>`, `IBaseRequest`, `INotification`, `IStreamRequest<T>`, `Unit` (`M:src/MediatR.Contracts/MediatR.Contracts.csproj:8,21,30-32`; `M:README.md:29-42`). `MediatR` itself targets `netstandard2.0;net6.0` and depends on `Microsoft.Extensions.DependencyInjection.Abstractions` 8.0.0 (`M:src/MediatR/MediatR.csproj:7,37`).

**Conduit.** Contracts live in `conduit`, which references `conduit.logging` and `Microsoft.Extensions.DependencyInjection.Abstractions` (`src/conduit/conduit.csproj:10-16`).

**Verdict.** Gap (small). Packaging, not runtime capability.

### 3.33 Public plumbing types

**MediatR 12.5.0.** Public but implementation-level:
- `MediatR.Wrappers`: `RequestHandlerBase`, `RequestHandlerWrapper<TResponse>`, `RequestHandlerWrapper`, `RequestHandlerWrapperImpl<,>`, `RequestHandlerWrapperImpl<>`, `NotificationHandlerWrapper`, `NotificationHandlerWrapperImpl<>` (`M:src/MediatR/Wrappers/RequestHandlerWrapper.cs:9-72`; `NotificationHandlerWrapper.cs:10-30`). Stream wrappers are `internal`.
- `MediatR.Registration.ServiceRegistrar` (`M:src/MediatR/Registration/ServiceRegistrar.cs:12-451`).
- `MediatR.Pipeline` behavior classes: `RequestPreProcessorBehavior<,>`, `RequestPostProcessorBehavior<,>`, `RequestExceptionProcessorBehavior<,>`, `RequestExceptionActionProcessorBehavior<,>`. These can be registered by hand.
- `NotificationHandlerExecutor` record (`M:src/MediatR/NotificationHandlerExecutor.cs:7`).

**Conduit.** No equivalents.

**Verdict.** Gap (small). The compat layer must decide which of these to expose; most applications never touch them.

## 4. Conduit features beyond 12.5.0

- `PushWithDebugAsync`/`PushObjectWithDebugAsync` return per-stage timings and a `ShortCircuited` flag (`src/conduit/IConduit.cs:30,57`; `src/conduit/Pipes/DebugResult.cs`).
- Separate typed interception for handler failures and other-stage failures (`IStageExceptionHandler`, `IStageExceptionAction`).
- Explicit `Order` on every exception participant.
- `RegisterPipe` with `IConduitPipeBuilder` for per-request stage lists, and `RegisterPipesFromAssemblyContaining` for custom `IPipe` types.
- Three-parameter default stages that receive the handler type (`src/conduit/Helpers/StageMaterializer.cs:50`).
- Duplicate pipe registration fails at startup (`PipeAlreadyRegisteredException`); the registry is locked after `Build` (`src/conduit/Pipes/PipeConfigurationRegistry.cs:40-50`).
- Later stages may replace an earlier stage's response (ADR-0005).
- Runtime-typed push rejects requests with ambiguous response types (ADR-0023).
- Stable exception contract: `StageFailedException`, `ValidationFailedException`, `PipeNotFoundException`, `StageNotFoundException` (ADR-0004).
- Debug stages that wire in only at `LOG_LEVEL=Debug` (ADR-0008).
- `conduit.validation`: `ModelValidator<,>`, `RuleBuilder`, `ValidationStage<,>`, `AddValidation`, `WithValidation`, per-pipe `ExcludeValidation` (`src/conduit.validation/ConfigurationBuilderExtensions.cs:17,38`; `src/conduit.validation/ConduitPipeBuilderExtensions.cs:21`).
- `conduit.aspnetcore.validation`: ProblemDetails middleware via `UseConduitValidation` (`src/conduit.aspnetcore.validation/ApplicationBuilderExtensions.cs:16`).
- `conduit.logging` (`ILog`, `ConsoleLog`) and `conduit.common` (`IEnvironment`).

## 5. Corrections to the old gap notes, as they apply to 12.5.0

Both old notes cite MediatR `main` (v15). Checked against the v12.5.0 tag:

**`docs/research/mediatr-feature-gap.md`**

1. **Item 3.** The `next` delegate in 12.5.0 is `RequestHandlerDelegate<TResponse>(CancellationToken t = default)` (`M:src/MediatR/IPipelineBehavior.cs:12`). The note omits that behaviors can swap the token, which is part of the behaviors gap.
2. **Item 4 and `ROADMAP.md:42` ("Pre/post-processors — not gaps").** Wrong for post-processors. A Conduit post stage never receives the response (3.18).
3. **Item 4, "auto-registered when `AutoRegisterRequestProcessors` is set".** By code reading, the 12.5.0 scan registers processor services but not the behaviors that run them, unless explicit `Add*Processor` calls were also made (3.19).
4. **Item 8.** Correct for 12.5.0: `RegisterGenericHandlers` and its four limits exist (3.28). Note the limits are process-global static state.
5. **Item 9, `Unit` "legacy/secondary".** In 12.5.0 the void path still runs `IPipelineBehavior<TRequest, Unit>` and returns `Unit.Value` (`M:src/MediatR/Wrappers/RequestHandlerWrapper.cs:55-71`). Behaviors for void requests are written against `Unit`.
6. **Item 9, licensing.** Not applicable to 12.5.0. No license key code exists in the tag's `src/`, and both packages declare `Apache-2.0`.
7. **Item 10, handler lifetime.** Correct for 12.5.0: handlers are always transient.
8. **Summary paragraph.** Says Conduit has no exception-handler analogue and no void request. Both now exist (ADR-0016, ADR-0024); the per-item updates already say so.

**`docs/research/mediatr-feature-gap-docs-check.md`**

1. **Item 1.** Constrained open behaviors work in 12.5.0, through the container (3.16). Nested or extra type parameters and `OpenBehaviorClosingStrategy` are **14.3**, not in 12.5.0.
2. **Item 4.** Cites `docs/source/Polymorphic-dispatch.md` and `Container-Feature-Support.md`, which do not exist at the tag. In 12.5.0 polymorphic registration comes from the scan's `IsAssignableFrom` check (3.7).
3. **Item 5.** Correct for 12.5.0 (`MediatR.Contracts` 2.0.1, netstandard2.0), but its citation is the 14-to-15 migration guide, which postdates 12.5.0.
4. **"Since v14.1.0, notification handlers are de-duplicated by type."** Not in 12.5.0. `NotificationHandlerWrapperImpl` does no de-duplication (`M:src/MediatR/Wrappers/NotificationHandlerWrapper.cs:24-26`).
5. **"Since v15.0.0, `0` disables" the generic limits.** 12.5.0's XML docs already say so (`M:src/MediatR/MicrosoftExtensionsDI/MediatrServiceConfiguration.cs:74-91`), but by code reading the code does not honor it consistently (3.28).
6. **"MediatR does now require an `ILoggerFactory`."** Not in 12.5.0.
7. **"13.x added netstandard2.0."** Wrong. `MediatR` 12.5.0 already targets `netstandard2.0;net6.0` (`M:src/MediatR/MediatR.csproj:7`); netstandard2.0 arrived in 12.0.0 (PR #821).
8. **Item 2's guess that an open-generic action "would probably run once per ancestor"** in Conduit. By code reading the same is true of MediatR 12.5.0 (3.23), so it is not a difference to preserve.
9. **Correction 4 (licensing) and the `LicenseKeyFactory`/grace-period notes** are post-12.5.0 and out of scope.

**`ROADMAP.md` entries that come from post-12.5.0 MediatR**

- **#9, default stages with nested or extra type parameters.** From MediatR 14.3 (`OpenBehaviorClosingStrategy`). Not a 12.5.0 parity item. ADR-0021's last paragraph cites the same 14.3 feature.
- #2 (streaming), #3 (behaviors), #4 (notifications, and its `ISender`/`IPublisher` follow-on) and #6 (value-type responses) are all present in 12.5.0.
- Not on the roadmap but 12.5.0 gaps: post-processors that read the response (3.18), generic handlers (3.28; `ROADMAP.md:44` calls this "not new capability"), open-generic exception participants (3.23), `TypeEvaluator`/multi-assembly scanning (3.27), `AutoRegisterRequestProcessors` (3.19), singleton mediator lifetime (3.29), contracts package (3.32).

## 6. Appendix: MediatR 12.5.0 public API

Every public type in `MediatR.Contracts` and `MediatR` at the tag, from source. XML doc comments omitted. Nullable annotations as in source.

### 6.1 Package `MediatR.Contracts` 2.0.1 (netstandard2.0)

Namespace `MediatR`:

```csharp
public interface IBaseRequest { }
public interface IRequest : IBaseRequest { }
public interface IRequest<out TResponse> : IBaseRequest { }
public interface INotification { }
public interface IStreamRequest<out TResponse> { }

public readonly struct Unit : IEquatable<Unit>, IComparable<Unit>, IComparable
{
    public static ref readonly Unit Value { get; }
    public static Task<Unit> Task { get; }
    public int CompareTo(Unit other);            // always 0
    int IComparable.CompareTo(object? obj);      // always 0
    public override int GetHashCode();           // always 0
    public bool Equals(Unit other);              // always true
    public override bool Equals(object? obj);    // obj is Unit
    public static bool operator ==(Unit first, Unit second);  // true
    public static bool operator !=(Unit first, Unit second);  // false
    public override string ToString();           // "()"
}
```

`MediatR` forwards `IBaseRequest`, `IRequest<>`, `IRequest`, `INotification` and `Unit` to this assembly (`M:src/MediatR/TypeForwardings.cs:4-8`). `IStreamRequest<>` is not forwarded.

### 6.2 Package `MediatR` 12.5.0 (netstandard2.0; net6.0)

Namespace `MediatR`:

```csharp
public interface ISender
{
    Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default);
    Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default) where TRequest : IRequest;
    Task<object?> Send(object request, CancellationToken cancellationToken = default);
    IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default);
    IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default);
}

public interface IPublisher
{
    Task Publish(object notification, CancellationToken cancellationToken = default);
    Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
        where TNotification : INotification;
}

public interface IMediator : ISender, IPublisher { }

public interface IRequestHandler<in TRequest, TResponse> where TRequest : IRequest<TResponse>
{
    Task<TResponse> Handle(TRequest request, CancellationToken cancellationToken);
}

public interface IRequestHandler<in TRequest> where TRequest : IRequest
{
    Task Handle(TRequest request, CancellationToken cancellationToken);
}

public interface INotificationHandler<in TNotification> where TNotification : INotification
{
    Task Handle(TNotification notification, CancellationToken cancellationToken);
}

public abstract class NotificationHandler<TNotification> : INotificationHandler<TNotification>
    where TNotification : INotification
{
    Task INotificationHandler<TNotification>.Handle(TNotification notification, CancellationToken cancellationToken);
    protected abstract void Handle(TNotification notification);
}

public interface IStreamRequestHandler<in TRequest, out TResponse> where TRequest : IStreamRequest<TResponse>
{
    IAsyncEnumerable<TResponse> Handle(TRequest request, CancellationToken cancellationToken);
}

public delegate Task<TResponse> RequestHandlerDelegate<TResponse>(CancellationToken t = default);

public interface IPipelineBehavior<in TRequest, TResponse> where TRequest : notnull
{
    Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken);
}

public delegate IAsyncEnumerable<TResponse> StreamHandlerDelegate<out TResponse>();

public interface IStreamPipelineBehavior<in TRequest, TResponse> where TRequest : notnull
{
    IAsyncEnumerable<TResponse> Handle(TRequest request, StreamHandlerDelegate<TResponse> next, CancellationToken cancellationToken);
}

public interface INotificationPublisher
{
    Task Publish(IEnumerable<NotificationHandlerExecutor> handlerExecutors, INotification notification,
        CancellationToken cancellationToken);
}

public record NotificationHandlerExecutor(object HandlerInstance, Func<INotification, CancellationToken, Task> HandlerCallback);

public class Mediator : IMediator
{
    public Mediator(IServiceProvider serviceProvider);                                   // uses ForeachAwaitPublisher
    public Mediator(IServiceProvider serviceProvider, INotificationPublisher publisher);
    public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default);
    public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default) where TRequest : IRequest;
    public Task<object?> Send(object request, CancellationToken cancellationToken = default);
    public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
        where TNotification : INotification;
    public Task Publish(object notification, CancellationToken cancellationToken = default);
    protected virtual Task PublishCore(IEnumerable<NotificationHandlerExecutor> handlerExecutors,
        INotification notification, CancellationToken cancellationToken);
    public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default);
    public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default);
}
```

Namespace `MediatR.NotificationPublishers`:

```csharp
public class ForeachAwaitPublisher : INotificationPublisher
{
    public Task Publish(IEnumerable<NotificationHandlerExecutor> handlerExecutors, INotification notification, CancellationToken cancellationToken);
}

public class TaskWhenAllPublisher : INotificationPublisher
{
    public Task Publish(IEnumerable<NotificationHandlerExecutor> handlerExecutors, INotification notification, CancellationToken cancellationToken);
}
```

Namespace `MediatR.Pipeline`:

```csharp
public interface IRequestPreProcessor<in TRequest> where TRequest : notnull
{
    Task Process(TRequest request, CancellationToken cancellationToken);
}

public interface IRequestPostProcessor<in TRequest, in TResponse> where TRequest : notnull
{
    Task Process(TRequest request, TResponse response, CancellationToken cancellationToken);
}

public interface IRequestExceptionHandler<in TRequest, TResponse, in TException>
    where TRequest : notnull
    where TException : Exception
{
    Task Handle(TRequest request, TException exception, RequestExceptionHandlerState<TResponse> state, CancellationToken cancellationToken);
}

public interface IRequestExceptionAction<in TRequest, in TException>
    where TRequest : notnull
    where TException : Exception
{
    Task Execute(TRequest request, TException exception, CancellationToken cancellationToken);
}

public class RequestExceptionHandlerState<TResponse>
{
    public bool Handled { get; private set; }
    public TResponse? Response { get; private set; }
    public void SetHandled(TResponse response);
}

public class RequestPreProcessorBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
{
    public RequestPreProcessorBehavior(IEnumerable<IRequestPreProcessor<TRequest>> preProcessors);
    public Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken);
}

public class RequestPostProcessorBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
{
    public RequestPostProcessorBehavior(IEnumerable<IRequestPostProcessor<TRequest, TResponse>> postProcessors);
    public Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken);
}

public class RequestExceptionProcessorBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
{
    public RequestExceptionProcessorBehavior(IServiceProvider serviceProvider);
    public Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken);
}

public class RequestExceptionActionProcessorBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
{
    public RequestExceptionActionProcessorBehavior(IServiceProvider serviceProvider);
    public Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken);
}
```

Namespace `MediatR.Entities`:

```csharp
public class OpenBehavior
{
    // Throws ArgumentNullException if null; InvalidOperationException if the type implements no IPipelineBehavior<,>.
    public OpenBehavior(Type openBehaviorType, ServiceLifetime serviceLifetime = ServiceLifetime.Transient);
    public Type OpenBehaviorType { get; }
    public ServiceLifetime ServiceLifetime { get; }
}
```

Namespace `MediatR.Wrappers` (public, implementation-level):

```csharp
public abstract class RequestHandlerBase
{
    public abstract Task<object?> Handle(object request, IServiceProvider serviceProvider, CancellationToken cancellationToken);
}

public abstract class RequestHandlerWrapper<TResponse> : RequestHandlerBase
{
    public abstract Task<TResponse> Handle(IRequest<TResponse> request, IServiceProvider serviceProvider, CancellationToken cancellationToken);
}

public abstract class RequestHandlerWrapper : RequestHandlerBase
{
    public abstract Task<Unit> Handle(IRequest request, IServiceProvider serviceProvider, CancellationToken cancellationToken);
}

public class RequestHandlerWrapperImpl<TRequest, TResponse> : RequestHandlerWrapper<TResponse>
    where TRequest : IRequest<TResponse>
{
    public override Task<object?> Handle(object request, IServiceProvider serviceProvider, CancellationToken cancellationToken);
    public override Task<TResponse> Handle(IRequest<TResponse> request, IServiceProvider serviceProvider, CancellationToken cancellationToken);
}

public class RequestHandlerWrapperImpl<TRequest> : RequestHandlerWrapper
    where TRequest : IRequest
{
    public override Task<object?> Handle(object request, IServiceProvider serviceProvider, CancellationToken cancellationToken);
    public override Task<Unit> Handle(IRequest request, IServiceProvider serviceProvider, CancellationToken cancellationToken);
}

public abstract class NotificationHandlerWrapper
{
    public abstract Task Handle(INotification notification, IServiceProvider serviceFactory,
        Func<IEnumerable<NotificationHandlerExecutor>, INotification, CancellationToken, Task> publish,
        CancellationToken cancellationToken);
}

public class NotificationHandlerWrapperImpl<TNotification> : NotificationHandlerWrapper
    where TNotification : INotification
{
    public override Task Handle(INotification notification, IServiceProvider serviceFactory,
        Func<IEnumerable<NotificationHandlerExecutor>, INotification, CancellationToken, Task> publish,
        CancellationToken cancellationToken);
}
```

`StreamRequestHandlerBase`, `StreamRequestHandlerWrapper<TResponse>`, `StreamRequestHandlerWrapperImpl<TRequest,TResponse>`, `MediatR.Internal.HandlersOrderer` and `MediatR.Internal.ObjectDetails` are `internal`.

Namespace `MediatR.Registration`:

```csharp
public static class ServiceRegistrar
{
    public static void SetGenericRequestHandlerRegistrationLimitations(MediatRServiceConfiguration configuration);
    public static void AddMediatRClassesWithTimeout(IServiceCollection services, MediatRServiceConfiguration configuration);
    public static void AddMediatRClasses(IServiceCollection services, MediatRServiceConfiguration configuration, CancellationToken cancellationToken = default);
    public static List<List<Type>> GenerateCombinations(Type requestType, List<List<Type>> lists, int depth = 0, CancellationToken cancellationToken = default);
    public static void AddRequiredServices(IServiceCollection services, MediatRServiceConfiguration serviceConfiguration);
}
```

### 6.3 Namespace `Microsoft.Extensions.DependencyInjection` (in package `MediatR`)

```csharp
public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddMediatR(this IServiceCollection services, Action<MediatRServiceConfiguration> configuration);
    public static IServiceCollection AddMediatR(this IServiceCollection services, MediatRServiceConfiguration configuration);
}

public enum RequestExceptionActionProcessorStrategy
{
    ApplyForUnhandledExceptions,
    ApplyForAllExceptions
}

public class MediatRServiceConfiguration
{
    // Properties
    public Func<Type, bool> TypeEvaluator { get; set; }                       // default: t => true
    public Type MediatorImplementationType { get; set; }                       // default: typeof(Mediator)
    public INotificationPublisher NotificationPublisher { get; set; }          // default: new ForeachAwaitPublisher()
    public Type? NotificationPublisherType { get; set; }                       // default: null; overrides NotificationPublisher
    public ServiceLifetime Lifetime { get; set; }                              // default: Transient
    public RequestExceptionActionProcessorStrategy RequestExceptionActionProcessorStrategy { get; set; } // default: ApplyForUnhandledExceptions
    internal List<Assembly> AssembliesToRegister { get; }
    public List<ServiceDescriptor> BehaviorsToRegister { get; }
    public List<ServiceDescriptor> StreamBehaviorsToRegister { get; }
    public List<ServiceDescriptor> RequestPreProcessorsToRegister { get; }
    public List<ServiceDescriptor> RequestPostProcessorsToRegister { get; }
    public bool AutoRegisterRequestProcessors { get; set; }                   // default: false
    public int MaxGenericTypeParameters { get; set; }                          // default: 10
    public int MaxTypesClosing { get; set; }                                   // default: 100
    public int MaxGenericTypeRegistrations { get; set; }                       // default: 125000
    public int RegistrationTimeout { get; set; }                               // default: 15000 (ms)
    public bool RegisterGenericHandlers { get; set; }                         // default: false

    // Assembly scanning
    public MediatRServiceConfiguration RegisterServicesFromAssemblyContaining<T>();
    public MediatRServiceConfiguration RegisterServicesFromAssemblyContaining(Type type);
    public MediatRServiceConfiguration RegisterServicesFromAssembly(Assembly assembly);
    public MediatRServiceConfiguration RegisterServicesFromAssemblies(params Assembly[] assemblies);

    // Pipeline behaviors
    public MediatRServiceConfiguration AddBehavior<TServiceType, TImplementationType>(ServiceLifetime serviceLifetime = ServiceLifetime.Transient);
    public MediatRServiceConfiguration AddBehavior<TImplementationType>(ServiceLifetime serviceLifetime = ServiceLifetime.Transient);
    public MediatRServiceConfiguration AddBehavior(Type implementationType, ServiceLifetime serviceLifetime = ServiceLifetime.Transient);
    public MediatRServiceConfiguration AddBehavior(Type serviceType, Type implementationType, ServiceLifetime serviceLifetime = ServiceLifetime.Transient);
    public MediatRServiceConfiguration AddOpenBehavior(Type openBehaviorType, ServiceLifetime serviceLifetime = ServiceLifetime.Transient);
    public MediatRServiceConfiguration AddOpenBehaviors(IEnumerable<Type> openBehaviorTypes, ServiceLifetime serviceLifetime = ServiceLifetime.Transient);
    public MediatRServiceConfiguration AddOpenBehaviors(IEnumerable<OpenBehavior> openBehaviors);

    // Stream behaviors
    public MediatRServiceConfiguration AddStreamBehavior<TServiceType, TImplementationType>(ServiceLifetime serviceLifetime = ServiceLifetime.Transient);
    public MediatRServiceConfiguration AddStreamBehavior(Type serviceType, Type implementationType, ServiceLifetime serviceLifetime = ServiceLifetime.Transient);
    public MediatRServiceConfiguration AddStreamBehavior<TImplementationType>(ServiceLifetime serviceLifetime = ServiceLifetime.Transient);
    public MediatRServiceConfiguration AddStreamBehavior(Type implementationType, ServiceLifetime serviceLifetime = ServiceLifetime.Transient);
    public MediatRServiceConfiguration AddOpenStreamBehavior(Type openBehaviorType, ServiceLifetime serviceLifetime = ServiceLifetime.Transient);

    // Pre-processors
    public MediatRServiceConfiguration AddRequestPreProcessor<TServiceType, TImplementationType>(ServiceLifetime serviceLifetime = ServiceLifetime.Transient);
    public MediatRServiceConfiguration AddRequestPreProcessor(Type serviceType, Type implementationType, ServiceLifetime serviceLifetime = ServiceLifetime.Transient);
    public MediatRServiceConfiguration AddRequestPreProcessor<TImplementationType>(ServiceLifetime serviceLifetime = ServiceLifetime.Transient);
    public MediatRServiceConfiguration AddRequestPreProcessor(Type implementationType, ServiceLifetime serviceLifetime = ServiceLifetime.Transient);
    public MediatRServiceConfiguration AddOpenRequestPreProcessor(Type openBehaviorType, ServiceLifetime serviceLifetime = ServiceLifetime.Transient);

    // Post-processors
    public MediatRServiceConfiguration AddRequestPostProcessor<TServiceType, TImplementationType>(ServiceLifetime serviceLifetime = ServiceLifetime.Transient);
    public MediatRServiceConfiguration AddRequestPostProcessor(Type serviceType, Type implementationType, ServiceLifetime serviceLifetime = ServiceLifetime.Transient);
    public MediatRServiceConfiguration AddRequestPostProcessor<TImplementationType>(ServiceLifetime serviceLifetime = ServiceLifetime.Transient);
    public MediatRServiceConfiguration AddRequestPostProcessor(Type implementationType, ServiceLifetime serviceLifetime = ServiceLifetime.Transient);
    public MediatRServiceConfiguration AddOpenRequestPostProcessor(Type openBehaviorType, ServiceLifetime serviceLifetime = ServiceLifetime.Transient);
}
```

Registration-method behavior worth matching in a compat layer (`M:src/MediatR/MicrosoftExtensionsDI/MediatrServiceConfiguration.cs`):

- The single-type `Add*` overloads (`AddBehavior(Type)`, `AddStreamBehavior(Type)`, `AddRequestPreProcessor(Type)`, `AddRequestPostProcessor(Type)`) register the implementation under every closed interface it implements, and throw `InvalidOperationException` if it implements none (lines 166-181, 296-311, 382-397, 467-481).
- The two-type overloads add one descriptor with no validation (lines 190-195, 274-279, 359-364, 445-450).
- `AddOpen*` throws `InvalidOperationException` unless the type is generic and implements the matching open interface (lines 203-224, 319-340, 405-426, 489-510).

`AddRequiredServices` (`M:src/MediatR/Registration/ServiceRegistrar.cs:387-433`) then:

1. `TryAdd`s `IMediator` (`MediatorImplementationType`, `Lifetime`), and `ISender`/`IPublisher` as factories over `IMediator`.
2. `TryAdd`s `INotificationPublisher` from the type (with `Lifetime`) or the instance.
3. `TryAddEnumerable`s the two exception behaviors if any handler/action implementation is registered, action behavior first under `ApplyForUnhandledExceptions`.
4. `TryAddEnumerable`s `RequestPreProcessorBehavior<,>` and the pre-processor list if that list is non-empty; the same for post-processors.
5. `TryAddEnumerable`s every behavior, then every stream behavior, in list order.

`AddMediatR` order: throw if no assemblies; copy the generic limits; scan under the timeout; add required services (`M:src/MediatR/MicrosoftExtensionsDI/ServiceCollectionExtensions.cs:42-57`).
