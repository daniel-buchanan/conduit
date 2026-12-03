# Roadmap

Gaps identified against MediatR 12.5.0, the last Apache-licensed release. Full detail, citations and migration notes are in [docs/research/mediatr-12.5.0-compatibility.md](docs/research/mediatr-12.5.0-compatibility.md) (referred to below as "the research"). Ranking follows the research's "Gaps, ranked" list (§2), re-ranked 2026-12-04; earlier status notes come from the 2026-09-19 review ([docs/research/mediatr-feature-gap.md](docs/research/mediatr-feature-gap.md)).

Policy: an item stays listed here until implemented. Once built, remove its entry — this file tracks what's outstanding, not a changelog.

## Priority order

### 1. Pipeline behaviors (onion-style middleware)

MediatR's `IPipelineBehavior<TRequest,TResponse>` runs code both before and after the handler, can inspect the result, can short-circuit without throwing, and can swap the cancellation token for inner steps. It is MediatR's most-used extension point. Conduit's `Stage` model is flat and sequential (`BuildablePipe.PushInternalAsync`, `src/conduit/Pipes/BuildablePipe.cs`); the only short-circuits are a thrown exception (`Pipe.HandleUnsuccessfulResult`, `src/conduit/Pipes/Pipe.cs`) or an exception handler calling `SetHandled` (ADR-0016). Research §3.15.

**Status**: intentional per [ADR-0002](docs/adr/0002-flat-sequential-stage-execution.md), which rejected a specific half-working `next`-delegate implementation — not a permanent rejection of wrap-before-and-after behavior in general. ADR-0002 itself notes a short-circuit mechanism should be designed explicitly if needed later. Large. Ranked first by the research because it blocks porting the most MediatR code (e.g. transaction wrapping, logging spans, result-inspecting authorization).

### 2. Notifications and publisher strategies (`INotification`/`Publish`)

MediatR's one-event-to-many-handlers dispatch, with a pluggable `INotificationPublisher` strategy (sequential vs. concurrent). Conduit enforces strict 1:1 `Pipe` registration (`PipeAlreadyRegisteredException`); no multi-handler dispatch path exists, so there is no route for domain events. Research §3.11–3.12.

**Status**: already tracked as a known gap in `CONTEXT.md`'s "Notification" glossary entry. Not currently required by any consumer. Large.

**Follow-on**: once Notification exists, split `IConduit` into a `Push`-only and a `Publish`-only interface (mirroring MediatR's `ISender`/`IPublisher`), so consumers can depend on just the one they need. Not independently prioritized — tied to this item.

### 3. Streaming requests and stream behaviors

MediatR's `IStreamRequest<TResponse>`/`IStreamRequestHandler` returning `IAsyncEnumerable<TResponse>`, plus `IStreamPipelineBehavior` wrapping them. Zero references to `IAsyncEnumerable` anywhere in Conduit's `src/`. Research §3.13–3.14.

**Status**: medium. Stream behaviors depend on the stream request path existing first.

### 4. Value-type responses

MediatR's `TResponse` is unconstrained. Conduit's `IRequest<TResult> where TResult : class` (`src/conduit/IRequest.cs`) rejects `int`, `bool`, `Guid` and similar, so those need a wrapper class. The `class` constraint repeats through `IConduit`, `IPipe`, `IRequestHandler` and the stage types, so removing it is a breaking change across the public surface. Research §3.5.

**Status**: added 2026-11-26. Medium. If it lands, `Unit` (the void-request response, ADR-0024) can become a struct.

### 5. Post-execution stages that read the response

MediatR's `IRequestPostProcessor<TRequest,TResponse>` receives the handler's response. Conduit's post-execution stages run after the handler but receive only the request (`src/conduit/Pipes/IPipeStage.cs`; `src/conduit/Pipes/BuildablePipe.cs`). A stage can replace the response (ADR-0005) but cannot read it, so post-processors that log, audit, cache or publish based on the response cannot be ported. Research §3.18.

**Status**: added 2026-12-04; previously listed under "Not gaps", which held for pre-processors only. Medium.

### 6. Generic handlers

MediatR's `RegisterGenericHandlers` lets the scan register open-generic request handlers, closing each over every scanned type that satisfies its constraints (with registration limits). Conduit's `RegisterHandlersFromAssemblyContaining` throws on an open generic type (`src/conduit/Helpers/ReflectionHelper.cs`); a closed form can only be registered by hand (`RegisterHandler<Ping, Pong, GenericHandler<Ping, Pong>>()`). The open-generic mechanism already works for framework stages (`ValidationStage<,>`). Research §3.28.

**Status**: added 2026-12-04; previously excluded from this roadmap as a hardening task. Small to medium.

### 7. Open-generic exception handlers and actions

MediatR's scan registers open-generic `IRequestExceptionHandler<,,>` and `IRequestExceptionAction<,>` implementations. Conduit's `RegisterExceptionHandlersFromAssemblyContaining` throws `InvalidOperationException` on a generic type (`src/conduit/Helpers/ReflectionHelper.cs`); manual `AddDescriptor` of an open generic is untested. Research §3.23.

**Status**: added 2026-12-04. Small.

### 8. Polymorphic (contravariant) dispatch

MediatR's handler-side interfaces are contravariant in the request, and its scan registers every concretion assignable to a closed interface, so a handler for a base type serves derived requests. Every Conduit handler and exception interface is invariant (`src/conduit/IRequestHandler.cs`, `src/conduit/Exceptions/Handling/IRequestExceptionHandler.cs`), and the exception runner closes on the exact `typeof(TRequest)` (`src/conduit/Pipes/ExceptionHandlerRunner.cs`). Research §3.7.

**Status**: added 2026-12-04. Small on its own; most of the payoff is base-type notification handlers, so design it with item 2.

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

## Not gaps (parity already exists)

- **Pre-processors** — Conduit's default pre-execution stages (`AddDefaultPreExecutionStage`) cover MediatR's `IRequestPreProcessor`. (Post-processors are item 5: post stages can't read the response.)
- **Assembly scanning / auto-registration** — `RegisterHandlersFromAssemblyContaining`, `RegisterExceptionHandlersFromAssemblyContaining`, `RegisterPipesFromAssemblyContaining` and `AddValidation()`'s app-domain scan cover `AddMediatR`'s scan. Missing scan inputs and filters are item 9.
- **Deliberate divergences** — void requests as `IRequest<Unit>` and invariant `IRequest<T>` (ADR-0024), `PushObjectAsync` as a separate strict method (ADR-0023), wrapping unhandled exceptions in `StageFailedException` (ADR-0004), and the transient `IConduit` (ADR-0017). Each is recorded in its ADR; see the research's verdict table for the full list.
