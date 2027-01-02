# Conduit

A MediatR-style request/response mediator for .NET: consumers define `IRequest<TResponse>` messages and `IRequestHandler` implementations, and `IConduit` routes a request to its handler through a configurable pipe of stages, without callers taking a direct dependency on the handler.

## Language

**Conduit**:
The single facade a consumer depends on to push a request and await its response, and to publish notifications; it is both a `Pump` and a `Sprinkler`. Resolves the right `Pipe` for the request/response type pair at runtime.

**Push**:
The verb for sending a request through the Conduit and awaiting its response (`PushAsync`). Deliberately not called `Send` (MediatR's term) — Conduit leans into its own plumbing metaphor (Conduit → Pipe → Stage), where you push a request down a pipe. `PushObjectAsync` pushes a request held as `object`, its response type found at runtime; it has its own name rather than being a `PushAsync` overload, so a typed request never falls into it (ADR-0023).
_Avoid_: Send, Dispatch.

**Pump / Sprinkler**:
The two halves of the `Conduit`, for code that needs only one (ADR-0029). A `Pump` (`IPump`) pushes requests and returns their responses, MediatR's `ISender`. A `Sprinkler` (`ISprinkler`) publishes `Notification`s to `Outlet`s, MediatR's `IPublisher`. `IConduit` is both.
_Avoid_: Sender, publisher.

**Pipe**:
The full ordered sequence of `Stage`s that a single `(TRequest, TResponse)` type pair runs through, from pre-execution through the `Handler` to post-execution. Exactly one `Pipe` may be registered per type pair (`PipeAlreadyRegisteredException` on duplicate) — Conduit is a strict 1:1 request/response mediator, not a pub/sub event bus.
_Avoid_: Pipeline (used interchangeably in comments, but "Pipe" is the canonical term), Handler chain.

**Stage**:
One unit of work within a `Pipe`. Stages execute as a flat, ordered sequence — each stage runs to completion before the next starts. There is no onion-style middleware chaining (a stage cannot itself decide whether to invoke "the next stage"); see [ADR-0002](docs/adr/0002-flat-sequential-stage-execution.md). Wrapping is done by `Valve`s, around the `Handler` only.
_Avoid_: Middleware, filter.

**Response-aware stage**:
A `Stage` that also receives the current response, as an `Optional<TResponse>`: **No response** before any stage has produced one, otherwise the latest response. It opts in by implementing `IResponseAwarePipeStage<TRequest,TResponse>`, usually by deriving from `ResponseAwarePipeStage<TRequest,TResponse>`. It is how a post-execution stage reads the `Handler`'s response, as MediatR's `IRequestPostProcessor` does ([ADR-0025](docs/adr/0025-response-aware-stages-opt-in-through-a-separate-interface.md)).
_Avoid_: Post-processor (MediatR's term; a response-aware stage can sit anywhere in the `Pipe`).

**Valve / Downstream**:
A wrapper around a `Pipe`'s `Handler`, onion-style (`IValve<TRequest,TResponse>`). It receives `Downstream<TResponse>`, the rest of the handler step: the next valve inward, or the `Handler`. It may run code before and after calling it, replace the response, not call it (which skips the `Handler` without throwing), or pass a different `CancellationToken` to it. Either side may produce **No response** (`Optional<TResponse>.None`), which replaces nothing. Valves wrap only the `Handler`; pre- and post-execution `Stage`s stay flat outside them ([ADR-0026](docs/adr/0026-valves-wrap-the-handler-and-stages-stay-flat.md)). Conduit's equivalent of MediatR's `IPipelineBehavior` (`RequestHandlerDelegate` → `Downstream`).
_Avoid_: Pipeline behavior, behavior, middleware (MediatR and ASP.NET terms).

**No response**:
What a `Stage`, `Valve` or `Downstream` produces when it has nothing to return, and what a response-aware stage sees before any stage has produced a response (`Optional<TResponse>.None`, or `HasResult` false on a `StageResult`). It replaces nothing (ADR-0005). It is tracked apart from the response value, so a value-type response such as `0` or `false` is a real response; a null reference is No response, never a response of null ([ADR-0031](docs/adr/0031-responses-may-be-value-types-and-presence-is-explicit.md)). A push that ends with No response returns `default`: `null` for a class, `default(T)` for a struct.
_Avoid_: null response, empty.

**Handler**:
The stage that contains the request's actual business logic (`IRequestHandler<TRequest,TResponse>`/`RequestHandler<TRequest,TResponse>`). A Handler *is* a Stage — it implements `IPipeStage` directly rather than being wrapped by a separate adapter stage.

**Void request / Unit**:
A request with no meaningful response (`IRequest`, shorthand for `IRequest<Unit>`; either declaration works). It is a request of `Unit`, the framework's placeholder response: a struct with one value, so a void request never ends with No response (ADR-0031). Being a request of `Unit` means it runs through the same `Pipe` machinery as a typed request. Its `Handler` derives from `RequestHandler<TRequest>` and returns a plain `Task`. Every request, typed or void, implements `IBaseRequest` (ADR-0024).
_Avoid_: Command (not a distinct type here), fire-and-forget (the push is still awaited).

**Descriptor**:
The config-time recipe for something the `Conduit` will construct or register (`PipeDescriptor`, `StageDescriptor`) — as opposed to a `Result` (`StageResult`, `DebugResult`), which is what a `Stage` or `Pipe` produces at runtime.

**Registry**:
The locked, startup-time store of `PipeDescriptor`s keyed by `(TRequest, TResponse)` (`IPipeConfigurationRegistry`). Populated once during `Build()` and then `Lock()`ed — it never evicts, expires, or recomputes entries, so it's a registry, not a cache.
_Avoid_: Cache — reads as transient/re-derivable data, which this isn't.

**RegisterHandler / RegisterPipe**:
The two ways to register a `Pipe`. `RegisterHandler` is the simple path: give it a `Handler`, and the default pre-/post-execution Stages are wrapped around it automatically. `RegisterPipe` is the full path: build the Stage list yourself via `IConduitPipeBuilder`, for custom stage ordering or non-default stages. Both support `ExcludeValidation`; `RegisterPipe` exists for stage-list control, not because it can do anything `RegisterHandler` can't with validation.

**ExcludeValidation**:
Per-`Pipe` opt-out from the globally registered default `ValidationStage`, available on both `RegisterHandler` (its `configure` callback) and `RegisterPipe` (`IConduitPipeBuilder`). Implemented by skipping any default stage that implements `IValidationPipeStage` — a marker interface, not a hardcoded reference to `ValidationStage`, so core `conduit` never needs to know the validation package exists.

**ModelValidator**:
The per-`(TRequest, TResponse)` validation contract (`IModelValidator<TRequest, TResponse>`) an app registers to validate a request before it reaches its `Handler`. Runs inside `ValidationStage`, one of the default pipe stages. Resolved from DI by request/response type pair; if none is registered, either passes silently or throws `ValidatorNotFoundException`, depending on `ThrowIfValidatorNotFound`.

**Rule**:
One property's full validation spec, built through `RuleBuilder.Should(...)` and stored as a `Rule<TRequest>` inside a `ModelValidator`. A single property can carry multiple Rules (e.g. `NotBe().Null()` and `Be().EqualTo(...)` on the same property), and a `ModelValidator` runs all its Rules, aggregating every failure into `ValidationResult.Errors` rather than stopping at the first one.
_Avoid_: Condition, for this level — a Rule *contains* a Condition, it isn't one.

**Condition**:
The terminal check inside a `Rule` — `Null`, `EqualTo`, `In`, `NullOrWhitespace`, etc. Selected via `Be()` (assert the condition holds) or `NotBe()` (assert it doesn't).
_Avoid_: Rule, for this level (see Rule).

**RuleBuilder**:
Fluent entry point (`IRuleBuilder<TRequest>`) a `ModelValidator` uses inside `AddRules` to declare its Rules: `Should(property)` → `Be()`/`NotBe()` → a terminal `Condition` method.

**Should**:
The verb that starts a `Rule`, selecting the property via a member-access expression tree so `PropertyName` on a resulting `ValidationError` is the real member name, not a guess (see [ADR-0006](docs/adr/0006-property-name-via-expression-trees.md)). Must be a pure member-access chain (`x => x.Foo` or `x => x.Foo.Bar`); anything else (a method call, an indexer) throws `ArgumentException` at registration time.

**In**:
The `Condition` asserting a property's value is contained in a supplied set.
_Avoid_: OneOf — identical behavior, kept only as a pre-existing alias for callers already using it. New Rules should use `In`.

**ValidationResult / ValidationError**:
The outcome of running a `ModelValidator` (or a single `Rule`) against a request: `IsValid`, plus on failure one `ValidationError` (`PropertyName` + `Message`) per failed `Condition` — a `ModelValidator` with several failing Rules produces one error per failure, not just the first.

**ValidationStage**:
The default pre-execution `Stage` that resolves and runs the registered `ModelValidator` for a `Pipe`'s `(TRequest, TResponse)` pair. Implements `IValidationPipeStage` so a `Pipe` configured with `ExcludeValidation` skips it, on either registration path.

**RequestExceptionHandler / RequestExceptionAction**:
Per-`(TRequest, TException)` interception points for exceptions thrown specifically by a `Pipe`'s `Handler` stage (`IRequestExceptionHandler<TRequest,TResponse,TException>`/`IRequestExceptionAction<TRequest,TException>`), named to mirror MediatR's equivalents directly. An `Action` observes/reacts and always lets the exception continue; a `Handler` may call `ExceptionHandlerState<TResponse>.SetHandled(response)` to supply a response instead, which short-circuits the rest of the `Pipe`. Handlers run first; actions run only if no handler handled the exception, unless `RunExceptionActionsForAllExceptions()` is configured (ADR-0022). Multiple registrations run in ascending `Order`; matching walks the exception's real inheritance chain.
_Avoid_: Middleware, pipeline behavior — these intercept exceptions per-type, they do not wrap-and-call-next (that is a `Valve`).

**StageExceptionHandler / StageExceptionAction**:
The same mechanism as `RequestExceptionHandler`/`RequestExceptionAction`, scoped instead to exceptions thrown by any `Stage` other than the `Handler` (pre-execution, post-execution, including framework stages like `ValidationStage<,>`). Kept as a separate interface pair rather than one shared interface so a consumer chooses "Handler failure" vs. "any other stage failure" at the type level, not inside a handler body.

**Short-circuit**:
The pipe-level effect of a `RequestExceptionHandler`/`StageExceptionHandler` calling `SetHandled`: the `Pipe` stops immediately and returns that response, running no further `Stage` — uniformly, regardless of which stage threw. This is the explicit, `Pipe`-level mechanism [ADR-0002](docs/adr/0002-flat-sequential-stage-execution.md) anticipated; a `Stage` still cannot decide for itself whether the next one runs.
_Avoid_: "abort"/"cancel" — unrelated to `CancellationToken`.

**Notification**:
What `IConduit.PublishAsync` sends to any number of `Outlet`s (`INotification`). Unlike a `Request`, it has no response, may reach no `Outlet` at all, and never passes through a `Pipe` or its `Stage`s or `Valve`s ([ADR-0027](docs/adr/0027-notifications-publish-to-outlets-found-by-notification-type.md)).
_Avoid_: Event (too broad), message.

**Outlet**:
Receives a published `Notification` (`IOutlet<TNotification>`). An outlet for a base class or interface, including `INotification` itself, also receives every notification derived from it. Conduit's equivalent of MediatR's `INotificationHandler`.
_Avoid_: Notification handler, subscriber.

**Manifold**:
Decides how a publish runs its `Outlet`s (`IManifold`): `SequentialManifold` (the default) one after another, or `ConcurrentManifold` all at once. Conduit's equivalent of MediatR's `INotificationPublisher`.
_Avoid_: Notification publisher, publisher, publish strategy.

