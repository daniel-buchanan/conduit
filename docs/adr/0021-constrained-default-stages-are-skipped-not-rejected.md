# A constrained default stage is skipped for pipes it doesn't fit, not rejected

A default stage registered with `AddDefaultPreExecutionStage`/`AddDefaultPostExecutionStage` was closed over every pipe's types unconditionally. A stage declared with a generic constraint, such as `TxStage<TRequest, TResponse> where TRequest : ICommand`, made `MakeGenericType` throw `ArgumentException` for every request that wasn't an `ICommand`. So one constrained default stage broke every non-matching pipe at build time.

`StageMaterializer.MaterializeAll` now drops an open generic default stage whose constraints a pipe's types don't satisfy, on both the `RegisterHandler` and `RegisterPipe` paths. That makes a constraint the way to scope a cross-cutting stage to a subset of requests, which is how MediatR treats a constrained open behavior and what code ported from MediatR expects.

Rejecting a constrained default stage at registration, with a clear error, was the alternative. It was rejected because it would rule out the scoping idiom altogether; the only ways left would be a `RegisterPipe` per request or a runtime type check inside the stage.

Skipping applies only to constraint violations. Misconfigurations still fail loudly with `InvalidOperationException` when the pipe is built:

- a default stage that doesn't take `(TRequest, TResponse)` or `(TRequest, TResponse, THandler)`;
- a three-parameter default stage on a `RegisterPipe` pipe, which has no handler type to close it over.

A `THandler` constraint is checked against `IRequestHandler<TRequest, TResponse>`, because that is what a `RegisterHandler` pipe closes `THandler` over, not the concrete handler type. A constraint naming a marker on the concrete handler therefore never matches.

MediatR 14.3 also closes open behaviors that have nested or extra type parameters by inferring them from constraints. Conduit still maps type parameters by position; that is tracked in `ROADMAP.md`.

One exception: a reference-type constraint on the response type parameter fails the pipe build on a value-type pipe instead of skipping the stage ([ADR-0031](0031-responses-may-be-value-types-and-presence-is-explicit.md)).
