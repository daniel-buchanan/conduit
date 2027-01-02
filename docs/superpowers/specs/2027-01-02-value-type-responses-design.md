# Value-type responses (Roadmap #4) — design

Status: implemented on `feat/value-type-responses` (2027-01-02). ADR-0031 is the lasting record; it also adds a rule decided during implementation: a default stage or valve declaring `where TResponse : class` fails the pipe build on a value-type pipe instead of being skipped.

## Problem

`IRequest<TResult> where TResult : class` rejects `int`, `bool`, `Guid` and other value-type responses, which MediatR allows. The `class` constraint repeats through every generic that carries `TResponse`. It also props up a design assumption: Conduit uses **null to mean "no response"** in four places:

- stage accumulation, `response = result.Response ?? response` (`BuildablePipe`, ADR-0005);
- a Valve's `Downstream` and its own return value ("either side may produce no response (null)");
- a response-aware stage's `currentResponse`;
- `PushAsync` returning `TResponse?` when no stage produced a response.

With the constraint gone, `TResponse?` on an unconstrained `T` is plain `T` for a struct, so `default` (`0`, `false`) can't be told apart from "no response". Presence has to be tracked separately from the value.

## Decisions

1. **Scope** — drop `where TResponse : class` everywhere in one breaking change: `IRequest<T>`, `IPump`, pipe and stage types, Valves, exception handlers/actions, configuration builders, and all of `conduit.validation`. `where TRequest : class` stays; struct requests are out of scope.
2. **Presence is explicit** — rejected alternatives: treating `default(T)` as no response (silently drops a legitimate `0`/`false`/`Guid.Empty`), and two parallel `class`/`struct` surfaces (duplicates every type).
3. **`Optional<T>`** — new public `readonly struct` in `conduit.Pipes`, next to `Downstream`: `HasValue`, `Value`, `Optional<T>.None`, implicit conversion from `T`. Used in exactly three places: `Downstream<TResponse>` returns `Task<Optional<TResponse>>`, `IValve.ExecuteAsync` returns `Task<Optional<TResponse>>`, and the response-aware `currentResponse` parameter becomes `Optional<TResponse>`. `StageResult` tracks presence internally (`HasResult`); accumulation checks it, not null. The implicit conversion keeps valve bodies such as `return await downstream(ct);` and `return cached;` compiling; code reading a downstream result needs `.Value`. Rejected: passing `StageResult` through `Downstream`, which drags `TRequest` into the Valve delegate.
4. **A null reference is still no response** — converting `null` to `Optional<T>` yields `None`, and a stage returning `WithResult(null)` after the handler produced `X` leaves `X` in place. ADR-0005 holds unchanged; presence only adds meaning for structs. Rejected: null as a real, overriding response, which would silently change existing pipes.
5. **`PushAsync` with no response returns `default`** — `null` for a class, `default(T)` for a struct, documented on `PushAsync`/`PushWithDebugAsync`. A struct handler always returns a value, so this arises only when a Valve skips the handler and returns `None`; callers who must distinguish declare `IRequest<int?>`. `PushObjectAsync` follows suit (boxed value; `null` for a class pipe with no response, boxed `default(T)` for a struct pipe with none). Rejected: a `NoResponseException` (breaks class callers relying on `null`) and returning `Optional<T>` from `PushAsync` (large caller-facing break, unlike MediatR).
6. **`Unit` becomes a struct** — ADR-0024 made it a class only because of the constraint. As a struct it matches MediatR, `Unit.Value` still works, and `default(Unit) == Unit.Value` means a void request can never be missing a response. Breaks code that null-checks a `Unit`.

## Documentation

- ADR-0031 `0031-responses-may-be-value-types-and-presence-is-explicit.md` covering decisions 1–6; ADR-0024 gets a one-line note that its "`Unit` is a class" rationale is superseded by 0031. ADR-0005 unchanged.
- `CONTEXT.md`: new **No response** entry (_Avoid_: null response, empty); Valve / Downstream, Response-aware stage and Void request / Unit entries reworded from "null" to `None` / struct.
- README examples that read a `Downstream` result.
- Remove Roadmap #4 in the commit that closes it.

## Delivery

- Branch `feat/value-type-responses`, one PR.
- TDD slices, each building green: `Optional<T>`; then the constraint drop with presence tracking; then `Unit` as a struct. Breaking commits carry `!` and a `BREAKING CHANGE:` footer.
- Tests in existing `test/conduit.tests` areas: value-type response through a pipe in `Pipes/`, Valve/`Optional` cases beside `ValveTests.cs`, a struct-response validator in `Validation/`.
- Follow-up: the paused MediatR bridge spec (`feat/mediatr-bridge`) should drop its envelope idea — `MediatR.IRequest<T>` can then map onto `conduit.IRequest<T>` directly — when that work resumes.
