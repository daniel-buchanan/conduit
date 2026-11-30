# Runtime-typed push is a separately named method on IConduit, and rejects an ambiguous response type

`IConduit` only had `PushAsync<TResponse>(IRequest<TResponse>)`, so a caller holding a request as `object` (deserialized from a queue, routed by a generic endpoint) had to close that generic method by reflection itself. MediatR covers this with `Send(object)`.

`IConduit` gains `PushObjectAsync(object)` and `PushObjectWithDebugAsync(object)`. Each takes the response type from the `IRequest<TResponse>` the request's runtime type implements, then goes through the same typed path, so pipe lookup and `PipeNotFoundException` behave the same as for a compile-time push. Three decisions shape them.

**A separate name, not a `PushAsync(object)` overload.** MediatR overloads `Send`. With an overload, a statically typed request whose response type can't be inferred, such as one implementing two `IRequest<>`, stops failing to compile: the compiler quietly picks the `object` overload instead, and the mistake turns into a runtime error. A separate name means the runtime-typed path is only reached when a caller asks for it.

**A request implementing several `IRequest<>` is rejected.** MediatR takes the first matching interface, whose order the runtime doesn't guarantee. `PushObjectAsync` throws `ArgumentException` instead of guessing which response the caller wants. A request implementing none throws `ArgumentException` too, as in MediatR.

**`IConduit` grows, rather than gaining a separate interface.** A separate interface would be one more thing to inject for a capability every Conduit has. Splitting `IConduit` by role is already planned alongside notifications (ROADMAP), which is when the push surface will be divided. The cost now is that a custom `IConduit` implementation must add both members.
