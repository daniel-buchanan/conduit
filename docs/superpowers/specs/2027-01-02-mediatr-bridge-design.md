# MediatR bridge — design (draft, paused)

Status: **paused mid-grilling** on 2027-01-02 to land Roadmap #4 (value-type responses) first. Resume from "Open questions".

Goal: a separate library in this repo that lets an app on MediatR 7.x swap the MediatR packages for this one with no code changes and identical runtime behavior, running on Conduit underneath.

## Settled

1. **Target surface** — `MediatR 7.0.0` + `MediatR.Extensions.Microsoft.DependencyInjection 7.x`: `IMediator` (`Send`, `Publish<T>`, `Publish(object)`), `IRequest`/`IRequest<T>`/`IBaseRequest`, `Unit` (struct), `IRequestHandler<,>`/`IRequestHandler<>`, `RequestHandler<,>`/`RequestHandler<>` (sync), `AsyncRequestHandler<>`, `INotification`, `INotificationHandler<>`, `NotificationHandler<>`, `IPipelineBehavior<,>` + `RequestHandlerDelegate<>`, `IRequestPreProcessor<>`/`IRequestPostProcessor<,>`, `ServiceFactory`, `Mediator`, `services.AddMediatR(...)` overloads. Skipped until a consumer needs them: hand-constructing `Mediator(ServiceFactory)` and overriding `PublishCore`.
2. **Namespace** — public types live in the `MediatR` namespace, so only the package reference changes. Internals live in `conduit.mediatr`. A second package in a Conduit-owned namespace was considered and rejected: C# can't compile one source file into two namespaces, so nearly every type would be duplicated, and side-by-side coexistence with real MediatR is already served by referencing native Conduit directly.
3. **Architecture** — adapter over Conduit: `IMediator.Send` routes through `IPump.PushAsync`, MediatR handlers become Conduit pipes.
4. **Drop-in bar** — compiles unchanged *and* behaves identically at runtime: exceptions surface raw (no `StageFailedException`/`OutletFailedException` wrapping), no default validation stage on bridged pipes.
5. **Intent** — migration shim, kept thin, with docs mapping each MediatR type to its native Conduit equivalent.
6. **Project shape** — `src/conduit.mediatr` (multi-targets `netstandard2.0;net10.0`, depends on `conduit`; core never depends on it) and a separate test project `test/conduit.mediatr.tests`. CLAUDE.md's "one xunit project for everything" rule must be updated in the same change.

## Open questions (proposed answers, not yet confirmed)

- **Q7 Value-type responses** — MediatR allows `IRequest<int>` and a struct `Unit`; Conduit's `IRequest<T> where T : class` does not. Proposed was an internal envelope request; the user chose instead to land Roadmap #4 first, which should let `MediatR.IRequest<T>` map onto `conduit.IRequest<T>` directly. Re-check once #4 lands.
- **Q8 Behaviors and processors** — map `IPipelineBehavior`, `IRequestPreProcessor` and `IRequestPostProcessor` all onto Valves, preserving MediatR 7's ordering (processors run as behaviors there).
- **Q9 Notifications** — `INotificationHandler<T>` becomes an Outlet under the default `SequentialManifold`; unwrap `OutletFailedException` so the first handler exception surfaces raw and stops the publish.
- **Q10 `AddMediatR` vs `AddConduit`** — `AddMediatR` calls `AddConduit` internally (ADR-0028 allows one call); an overload taking `Action<IConduitConfigurationBuilder>` serves apps also using native Conduit. Transient lifetimes, matching MediatR.DI 7.
- **Q11 Glossary term** — "MediatR bridge" (avoid: shim, compat layer); "bridged handler" / "bridged behavior" for adapted types. Add to CONTEXT.md once confirmed.

Still unvisited after those: polymorphic (contravariant) request dispatch parity with 7.x, `ServiceFactory` registration, `Publish(object)` dispatch, package id.
