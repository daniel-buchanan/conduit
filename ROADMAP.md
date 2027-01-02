# Roadmap

Gaps identified against MediatR 12.5.0, the last Apache-licensed release. Full detail, citations and migration notes are in [docs/research/mediatr-12.5.0-compatibility.md](docs/research/mediatr-12.5.0-compatibility.md) (referred to below as "the research"). Ranking follows the research's "Gaps, ranked" list (§2), re-ranked 2026-12-04; earlier status notes come from the 2026-09-19 review ([docs/research/mediatr-feature-gap.md](docs/research/mediatr-feature-gap.md)).

Policy: an item stays listed here until implemented. Once built, remove its entry — this file tracks what's outstanding, not a changelog.

## Priority order

### 3. Streaming requests and stream behaviors

MediatR's `IStreamRequest<TResponse>`/`IStreamRequestHandler` returning `IAsyncEnumerable<TResponse>`, plus `IStreamPipelineBehavior` wrapping them. Zero references to `IAsyncEnumerable` anywhere in Conduit's `src/`. Research §3.13–3.14.

**Status**: medium. Stream behaviors depend on the stream request path existing first.

### 4. Value-type responses

MediatR's `TResponse` is unconstrained. Conduit's `IRequest<TResult> where TResult : class` (`src/conduit/IRequest.cs`) rejects `int`, `bool`, `Guid` and similar, so those need a wrapper class. The `class` constraint repeats through `IConduit`, `IPipe`, `IRequestHandler` and the stage types, so removing it is a breaking change across the public surface. Research §3.5.

**Status**: added 2026-11-26. Medium. If it lands, `Unit` (the void-request response, ADR-0024) can become a struct.

### 6. Generic handlers

MediatR's `RegisterGenericHandlers` lets the scan register open-generic request handlers, closing each over every scanned type that satisfies its constraints (with registration limits). Conduit's `RegisterHandlersFromAssemblyContaining` throws on an open generic type (`src/conduit/Helpers/ReflectionHelper.cs`); a closed form can only be registered by hand (`RegisterHandler<Ping, Pong, GenericHandler<Ping, Pong>>()`). `RegisterOutletsFromAssemblyContaining` throws on an open-generic outlet (`LogOutlet<T> : IOutlet<T>`) the same way, which MediatR's scan registers. The open-generic mechanism already works for framework stages (`ValidationStage<,>`). Research §3.28.

**Status**: added 2026-12-04; previously excluded from this roadmap as a hardening task. Small to medium.

### 7. Open-generic exception handlers and actions

MediatR's scan registers open-generic `IRequestExceptionHandler<,,>` and `IRequestExceptionAction<,>` implementations. Conduit's `RegisterExceptionHandlersFromAssemblyContaining` throws `InvalidOperationException` on a generic type (`src/conduit/Helpers/ReflectionHelper.cs`); manual `AddDescriptor` of an open generic is untested. Research §3.23.

**Status**: added 2026-12-04. Small.

### 8. Polymorphic (contravariant) dispatch for requests

MediatR's handler-side interfaces are contravariant in the request, and its scan registers every concretion assignable to a closed interface, so a handler for a base type serves derived requests. Notifications already have this: outlets for a base type receive derived notifications (ADR-0027). Every Conduit handler and exception interface is invariant (`src/conduit/IRequestHandler.cs`, `src/conduit/Exceptions/Handling/IRequestExceptionHandler.cs`), and the exception runner closes on the exact `typeof(TRequest)` (`src/conduit/Pipes/ExceptionHandlerRunner.cs`). Research §3.7.

**Status**: added 2026-12-04; narrowed 2026-12-14 to requests and exception handlers once notifications landed. Small.

### 9. Scan options

Conduit's scans take only generic `<TLocator>` overloads, one assembly per call, with no filter (`src/conduit/IConduitConfigurationBuilder.cs`). MediatR also scans by `Type`, `Assembly` and several assemblies at once, filters with `TypeEvaluator`, and can auto-register pre/post-processors (`AutoRegisterRequestProcessors`); Conduit has no scan for stages. Scanning an `Assembly` value (a loaded plugin) currently needs reflection to close the generic method. ADR-0020 already anticipates a lambda selector. Research §3.19, §3.27.

**Status**: added 2026-12-04. Small.

### 10. Singleton mediator lifetime

MediatR's `cfg.Lifetime` lets `IMediator` be registered as a singleton. Conduit's `IConduit` is always transient and resolves from the caller's scope (`src/conduit/ServiceCollectionExtensions.cs`); pipes and handlers are scoped. Research §3.29.

**Status**: added 2026-12-04. Small. A singleton `IConduit` would resolve scoped services from the root provider, which [ADR-0017](docs/adr/0017-conduit-resolves-pipes-from-the-callers-scope.md) rejects; building this means changing handler lifetimes or resolving through a scope factory.

### 11. Contracts-only package

MediatR ships `MediatR.Contracts` (`IRequest`, `IBaseRequest`, `INotification`, `IStreamRequest`, `Unit`) as a dependency-free `netstandard2.0` package, so request types can live in assemblies that don't reference the mediator. Conduit's contracts live in `conduit`, which references `conduit.logging` and `Microsoft.Extensions.DependencyInjection.Abstractions` (`src/conduit/conduit.csproj`). Research §3.32.

**Status**: added 2026-12-04. Small. Packaging, not runtime capability.

### 12. Public plumbing types

MediatR exposes implementation-level types publicly: `MediatR.Wrappers` request/notification wrappers, `ServiceRegistrar`, and the pipeline behavior classes (`RequestPreProcessorBehavior<,>` etc.) that can be registered by hand. Conduit has no equivalents. Research §3.33.

**Status**: added 2026-12-04. Small. Most applications never touch these; relevant mainly to a MediatR compatibility layer deciding what to expose.

### 13. Default stages with nested or extra type parameters

MediatR 14.3+ (beyond the 12.5.0 baseline) closes an open behavior whose type parameters don't map one-to-one onto `(TRequest, TResponse)`, such as `CachingBehavior<TRequest, TResponse, TKey> where TRequest : ICacheable<TKey>`, by inferring the extra parameters from its constraints (`OpenBehaviorClosingStrategy`). Conduit's `StageMaterializer` maps type parameters by position: two means `(TRequest, TResponse)`, three means `(TRequest, TResponse, THandler)`, and anything else throws (ADR-0021).

**Status**: added 2026-11-30 from the MediatR docs check ([docs/research/mediatr-feature-gap-docs-check.md](docs/research/mediatr-feature-gap-docs-check.md), item 1). Minor; build when a consumer needs it.

### 14. Valve registration overloads

MediatR registers behaviors through `AddBehavior` (4 overloads, generic and `Type`-based), `AddOpenBehavior` and `AddOpenBehaviors(...)`. Conduit's global builder has only `AddValve(Type)` (`src/conduit/IConduitConfigurationBuilder.cs`), which covers `AddOpenBehavior` because an open generic valve can't be a generic type argument. There is no generic `AddValve<TValve>()` for a closed global valve (the per-pipe builder has one), and no way to add several valves in one call. Research §3.15.

**Status**: added 2026-12-06 from the review of the valves PR. Small. Convenience only: `AddValve(typeof(TValve))` does the same job.

**Related**: `AddValve` returns `IConduitConfigurationBuilder` so it chains, but its neighbours `AddDefaultPreExecutionStage` and `AddDefaultPostExecutionStage` return `void`. Make the default-stage methods return the builder too, in the same change that adds these overloads. It's a breaking change for any custom `IConduitConfigurationBuilder` implementation (ADR-0007).

## Test gaps

Not MediatR gaps, and outside the ranking above. Edge cases that no test covers yet; each may turn up a bug rather than just add coverage, so decide the intended behaviour before writing the test.

### Concurrent pushes and publishes in one scope

No test runs `PushAsync` or `PublishAsync` concurrently on one `IConduit`, or on several resolved from the same scope. `Conduit` is transient, but the pipes, handlers, stages and outlets it resolves are scoped (ADR-0017), so concurrent calls share those instances. A stage or handler that keeps per-call state in a field would race. Decide whether Conduit promises anything here (MediatR promises nothing), then either test the promise or document that a scope is not safe for concurrent use.

**Status**: added 2027-01-02. Small.

### Push with a token cancelled before it starts

The publish side checks the caller's token before running any outlet, so a cancelled publish runs no outlet that ignores its token (ADR-0027, `PublishCancellationTests`). The push side has tests only where a stage observes the token (`PipeExceptionWrappingTests.Cancellation_Of_The_Callers_Token_Should_Pass_Through_Unwrapped`, `ReturnedExceptionHandlingTests`). Nothing shows whether a push with an already-cancelled token still runs stages and a handler that ignore it. Decide whether `Pipe` should check the token before each stage, as the manifolds do, then test it.

**Status**: added 2027-01-02. Small.

## Not gaps (parity already exists)

- **Pre/post-processors** — Conduit's default pre-execution stages (`AddDefaultPreExecutionStage`) cover MediatR's `IRequestPreProcessor`. A response-aware stage after the handler (`ResponseAwarePipeStage<,>`, ADR-0025) covers `IRequestPostProcessor`.
- **Assembly scanning / auto-registration** — `RegisterHandlersFromAssemblyContaining`, `RegisterExceptionHandlersFromAssemblyContaining`, `RegisterPipesFromAssemblyContaining`, `RegisterOutletsFromAssemblyContaining` and `AddValidation()`'s app-domain scan cover `AddMediatR`'s scan. Missing scan inputs and filters are item 9.
- **`ISender` / `IPublisher` / `IMediator`** — `IPump`, `ISprinkler` and `IConduit`, which is both (ADR-0029).
- **Notifications** — `INotification`, `IOutlet<T>` and `PublishAsync`/`PublishObjectAsync`, with `SequentialManifold`/`ConcurrentManifold` and base-type outlets, cover `INotification`/`Publish` and `INotificationPublisher` (ADR-0027).
- **Deliberate divergences** — void requests as `IRequest<Unit>` and invariant `IRequest<T>` (ADR-0024), `PushObjectAsync` as a separate strict method (ADR-0023), wrapping unhandled exceptions in `StageFailedException` (ADR-0004), and the transient `IConduit` (ADR-0017). Each is recorded in its ADR; see the research's verdict table for the full list.
