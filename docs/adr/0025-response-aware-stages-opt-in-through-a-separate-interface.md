# A stage reads the current response by opting in through a separate interface

A post-execution `Stage` received only the request. It could replace the response (ADR-0005), but it could not read the response it was replacing. So a stage that audits, caches or publishes based on the handler's response could not be written. That made MediatR's `IRequestPostProcessor<TRequest, TResponse>`, which receives the response, impossible to port.

Conduit adds `IResponseAwarePipeStage<TRequest, TResponse>`, which extends `IPipeStage<TRequest, TResponse>` with an `ExecuteAsync` overload that also takes `TResponse? response`. The base class `ResponseAwarePipeStage<,>` implements both overloads. A subclass overrides one `ExecuteInternalAsync` that receives the response. The request-only overload passes null. The pipe calls the response-aware overload for any stage that implements the interface, and passes the current response: null if no earlier stage has produced one, otherwise the latest non-null response. Under ADR-0005 a later stage may override the handler's response, so a stage after an override sees the overriding value, not the handler's. Execution stays flat and sequential (ADR-0002): the stage sees the response after the earlier stages have run, but does not wrap them.

**Rejected: add `TResponse? response` to `IPipeStage.ExecuteAsync` itself.** One code path and no type check in the pipe, but every stage in every consumer, handlers included, would have to change its signature for a value most stages ignore. An opt-in interface keeps existing stages untouched and costs one `is` check per stage.

**The current response, not only the handler's.** A stage could instead receive the handler's response alone. But ADR-0005 makes the response a running value that any stage may replace. Passing the value the pipe would return at that point keeps a response-aware stage consistent with what the caller gets back.

`Pipe.ExecuteStage` gains an overload that takes the current response. The old signature is kept and passes null, so a custom `Pipe` subclass that calls it still compiles.
