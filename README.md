# Conduit

A MediatR-style request/response mediator for .NET. Consumers define `IRequest<TResponse>` messages and `IRequestHandler` implementations; `IConduit` routes each request to its handler through a configurable pipe of stages, without callers taking a direct dependency on the handler.

`conduit`, `conduit.common`, `conduit.logging`, and `conduit.validation` target `netstandard2.0;net10.0`. `conduit.aspnetcore.validation` targets `net10.0` only.

## Install

```
dotnet add package Conduit
```

> Not yet published to NuGet — this is the intended install path once it is. Until then, reference the projects under `src/` directly.

## Quick start

Define a request and its handler:

```csharp
public class GetGreeting : IRequest<GreetingResponse>
{
    public required string Name { get; init; }
}

public class GreetingResponse
{
    public required string Message { get; init; }
}

public class GetGreetingHandler(ILog logger) : RequestHandler<GetGreeting, GreetingResponse>(logger)
{
    public override Task<GreetingResponse> HandleAsync(GetGreeting request, CancellationToken cancellationToken = default)
        => Task.FromResult(new GreetingResponse { Message = $"Hello, {request.Name}!" });
}
```

Register it and push a request through its pipe:

```csharp
services.AddConduit(config =>
{
    config.RegisterHandler<GetGreeting, GreetingResponse, GetGreetingHandler>();
    // or scan an assembly for every handler at once:
    // config.RegisterHandlersFromAssemblyContaining<Program>();
});

var response = await conduit.PushAsync(new GetGreeting { Name = "World" });
```

Call `AddConduit` once per service collection; a second call throws `ConduitAlreadyRegisteredException` ([ADR-0028](docs/adr/0028-addconduit-may-be-called-once-per-service-collection.md)).

`PushAsync` throws `PipeNotFoundException` if no pipe is registered for the request/response pair. `PushWithDebugAsync` returns the same response wrapped with per-stage timing.

When the request type is only known at runtime (deserialized from a queue, routed by a generic endpoint), push it with `PushObjectAsync`. Conduit takes the response type from the `IRequest<TResponse>` the request implements:

```csharp
object request = JsonSerializer.Deserialize(body, requestType)!;
object? response = await conduit.PushObjectAsync(request);
```

A request with nothing to return implements `IRequest`, and its handler derives from `RequestHandler<TRequest>`. Its response type is `Unit`, so explicit registration uses `RegisterHandler<TRequest, Unit, THandler>` ([ADR-0024](docs/adr/0024-void-requests-are-requests-of-unit-and-irequest-stays-invariant.md)):

```csharp
public record ArchiveOrder(Guid Id) : IRequest;

public class ArchiveOrderHandler(ILog logger) : RequestHandler<ArchiveOrder>(logger)
{
    public override Task HandleAsync(ArchiveOrder request, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}

await conduit.PushAsync(new ArchiveOrder(id));
```

Every request, typed or void, implements `IBaseRequest`.

`IConduit` is transient and resolves pipes and handlers from the scope it was resolved in. Inject it into controllers or other scoped services; from a singleton (e.g. a `BackgroundService`), create a scope and resolve `IConduit` from it ([ADR-0017](docs/adr/0017-conduit-resolves-pipes-from-the-callers-scope.md)).

Code that only pushes can depend on `IPump`, and code that only publishes on `ISprinkler`; `IConduit` is both, and all three are registered ([ADR-0029](docs/adr/0029-iconduit-splits-into-ipump-and-isprinkler.md)). They're Conduit's equivalents of MediatR's `ISender` and `IPublisher`.

## Valves

A valve wraps a pipe's handler, onion-style: code before and after it, reading or replacing its response, skipping it, or giving it a different cancellation token. It's Conduit's equivalent of MediatR's `IPipelineBehavior`. A valve receives `Downstream<TResponse>`, the rest of the handler step, and calls it to let the request flow on.

An open generic valve is closed over each pipe's request and response types, so one valve can wrap every pipe:

```csharp
public class TimingValve<TRequest, TResponse>(ILog logger) : IValve<TRequest, TResponse>
    where TRequest : class, IRequest<TResponse>
{
    public async Task<Optional<TResponse>> ExecuteAsync(TRequest request, Downstream<TResponse> downstream, CancellationToken cancellationToken)
    {
        var timer = Stopwatch.StartNew();
        var response = await downstream(); // no token: the handler gets the push's token
        logger.Debug($"{typeof(TRequest).Name} handled in {timer.ElapsedMilliseconds}ms");
        return response;
    }
}
```

A closed valve fits one request/response pair. This one skips the handler on a cache hit by returning without calling `downstream`:

```csharp
public class GreetingCacheValve(IMemoryCache cache) : IValve<GetGreeting, GreetingResponse>
{
    public async Task<Optional<GreetingResponse>> ExecuteAsync(GetGreeting request, Downstream<GreetingResponse> downstream, CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(request.Name, out GreetingResponse? cached))
            return cached; // handler skipped

        var response = await downstream();
        if (response.HasValue)
            cache.Set(request.Name, response.Value, TimeSpan.FromMinutes(5));
        return response;
    }
}
```

```csharp
services.AddConduit(config =>
{
    config.AddValve(typeof(TimingValve<,>)); // every pipe it fits
    config.RegisterPipe<GetGreeting, GreetingResponse>(pipe => pipe
        .AddValve<GreetingCacheValve>()      // this pipe only, inside the global valves
        .AddHandler<GetGreetingHandler>());

    // A closed valve can also be added globally. It then wraps its own pair's pipe on either registration path:
    // config.AddValve(typeof(GreetingCacheValve));
});
```

The first valve added is the outermost. An open generic valve must take exactly `(TRequest, TResponse)`, in that order, and is skipped on pipes whose types don't satisfy its constraints. A closed valve applies only to its own request/response pair. `AddValve` registers the valve as transient unless you've already registered it.

Valves wrap only the handler. Pre- and post-execution stages stay a flat sequence outside them, so post stages still run when a valve skips the handler. To skip it, return without calling `downstream`, and return `Optional<TResponse>.None` for no response. `Downstream` and a valve return `Optional<TResponse>`, so a value-type response such as `0` is never mistaken for no response; a response converts to it implicitly, and a null reference converts to `None` (ADR-0031). An exception thrown by a valve counts as a handler exception, so `IRequestExceptionHandler` sees it. Calling `downstream` twice runs the handler twice. See [ADR-0026](docs/adr/0026-valves-wrap-the-handler-and-stages-stay-flat.md).

## Notifications

A notification is published to every outlet that accepts it, including none. It's Conduit's equivalent of MediatR's `INotification`/`Publish`, with `IOutlet<TNotification>` in place of `INotificationHandler`:

```csharp
public record OrderShipped(Guid OrderId) : INotification;

public class EmailCustomer(IEmailSender email) : IOutlet<OrderShipped>
{
    public Task HandleAsync(OrderShipped notification, CancellationToken cancellationToken)
        => email.SendShippedAsync(notification.OrderId, cancellationToken);
}

await conduit.PublishAsync(new OrderShipped(orderId));
```

An outlet for a base class or interface also receives every notification derived from it, so an outlet for `INotification` receives them all:

```csharp
public class AuditEverything(IAuditLog audit) : IOutlet<INotification>
{
    public Task HandleAsync(INotification notification, CancellationToken cancellationToken)
        => audit.RecordAsync(notification, cancellationToken);
}
```

```csharp
services.AddConduit(config =>
{
    config.RegisterOutletsFromAssemblyContaining<Program>(); // or RegisterOutlet<OrderShipped, EmailCustomer>()
    config.UseManifold<ConcurrentManifold>();                 // optional: run outlets all at once
});
```

Outlets run most specific first: outlets for the notification's own type, then its base classes, then its interfaces. They're registered as scoped, and registering the same outlet for the same notification twice registers it once. A manifold decides how they run: `SequentialManifold`, the default, runs them one after another, and `ConcurrentManifold` runs them all at once. Concurrent outlets share the caller's scope, so a scoped service that doesn't allow parallel use, such as an EF Core `DbContext`, will fail when two outlets use it at the same time; keep such outlets sequential, or give each its own scope. You can write your own `IManifold`. `PublishObjectAsync` publishes a notification whose type is only known at runtime.

An outlet's exception arrives wrapped in `OutletFailedException`, as a stage's does in `StageFailedException`. A sequential publish stops at the first failure. A concurrent one lets every outlet finish, and if several fail, one `OutletFailedException` holds them all. Conduit's own exceptions, such as `ValidationFailedException` from a request an outlet pushes, and cancellation of your token, come through unwrapped. Once your token is cancelled, no further outlets start; if an outlet also failed, even with one of Conduit's own exceptions, you get `OutletCancelledException`, an `OperationCanceledException` with that failure inside. Stages, valves, validation and exception handlers don't run on publish. See [ADR-0027](docs/adr/0027-notifications-publish-to-outlets-found-by-notification-type.md).

## Validation

The optional `conduit.validation` package adds a `ValidationStage` that runs before your handler:

```csharp
public class GetGreetingValidator : ModelValidator<GetGreeting, GreetingResponse>
{
    protected override void AddRules(IRuleBuilder<GetGreeting> ruleBuilder)
    {
        ruleBuilder.Should(x => x.Name).NotBe().Null();
        ruleBuilder.Should(x => x.Name).NotBe().NullOrWhitespace();
        ruleBuilder.AddRule(new NotOnBlocklistRule()); // your own IRule<GetGreeting>
    }
}
```

For a check `Should(...)` can't express, such as one comparing two properties or calling another service, implement `IRule<TRequest>` and add it with `AddRule`. Its errors are collected alongside the other rules' errors.

```csharp
services.AddConduit(config =>
{
    config.RegisterHandlersFromAssemblyContaining<Program>();
    config.AddValidation(); // scans already-loaded assemblies for ModelValidator<,> implementations
});

app.UseConduitValidation(); // ASP.NET Core middleware: maps Conduit exceptions to ProblemDetails responses
```

A failing validator throws `ValidationFailedException` (aggregating every failed rule, not just the first). The middleware returns 400 for `ValidationFailedException`, and 500 for `StageFailedException` and `ValidatorNotFoundException`; anything else is rethrown. Opt a specific pipe out with `ExcludeValidation()` on `RegisterHandler`'s `configure` callback or `RegisterPipe`'s builder.

## Exception handling

Intercept an exception for one request type instead of letting it surface as `StageFailedException`. `IRequestExceptionHandler`/`IRequestExceptionAction` see exceptions from the handler; `IStageExceptionHandler`/`IStageExceptionAction` see exceptions from every other stage. A handler can supply a response, which ends the pipe. An action only observes, and by default runs only when no handler handled the exception:

```csharp
public class GreetingFallback : IRequestExceptionHandler<GetGreeting, GreetingResponse, TimeoutException>
{
    public int Order => 0; // lower runs first

    public Task HandleAsync(GetGreeting request, TimeoutException exception,
        ExceptionHandlerState<GreetingResponse> state, CancellationToken cancellationToken)
    {
        state.SetHandled(new GreetingResponse { Message = "Hello, whoever you are." });
        return Task.CompletedTask;
    }
}
```

```csharp
services.AddConduit(config =>
{
    config.RegisterHandlersFromAssemblyContaining<Program>();
    config.RegisterExceptionHandlersFromAssemblyContaining<Program>(); // registers every handler and action as Scoped
});
```

Matching walks the exception's type hierarchy, so a handler for `Exception` catches everything. Conduit's own exceptions (`ValidationFailedException`, `StageFailedException`, `ValidatorNotFoundException`) and caller cancellation bypass exception handlers. To run actions for every exception, before the handlers, call `config.RunExceptionActionsForAllExceptions()`. See [ADR-0016](docs/adr/0016-request-and-stage-exception-handlers.md) and [ADR-0022](docs/adr/0022-exception-actions-run-only-for-unhandled-exceptions.md).

## Concepts and vocabulary

`Conduit` → `Pipe` → `Stage` is the core plumbing metaphor (deliberately not MediatR's `Send`/pipeline behavior naming). Full canonical vocabulary, including terms to avoid, lives in [CONTEXT.md](CONTEXT.md).

## Design decisions

Significant design decisions are recorded as ADRs in [docs/adr/](docs/adr/).

## Benchmarks

Measured with [BenchmarkDotNet](https://benchmarkdotnet.org/) v0.14.0 on an Apple M1 (8 cores), .NET 10.0.1, macOS 27.0. Reproduce with:

```
dotnet run -c Release --project test/conduit.benchmarks -- --filter '*'
```

**Push path** — cost of each layer between calling code and a handler:

| Method | Mean | Allocated | vs. baseline |
|---|---:|---:|---:|
| Direct `Pipe` call (no facade) | 864.2 ns | 1.84 KB | 1.00x |
| Via `IConduit` facade | 1,184.6 ns | 2.20 KB | 1.37x |
| One stage, no validation | 1.131 μs | 2.17 KB | 1.00x |
| + `ValidationStage` | 1.730 μs | 4.17 KB | 1.53x |
| One stage | 1.100 μs | 2.20 KB | 1.00x |
| + a second no-op stage | 1.621 μs | 3.50 KB | 1.47x |
| No default stage wired in | 1.140 μs | 2.17 KB | 1.00x |
| + a no-op default stage | 1.616 μs | 3.48 KB | 1.42x |

**Configuration** — one-time cost of registering handlers at startup:

| Method | Mean | Allocated |
|---|---:|---:|
| `RegisterHandlersFromAssemblyContaining` (assembly scan) | 4.062 μs | 12.64 KB |
| `RegisterHandler` (explicit) | 5.219 μs | 15.24 KB |

**Validation**:

| Method | Mean | Allocated |
|---|---:|---:|
| `ValidateAsync` (run rules) | 68.60 ns | 344 B |
| Construct a validator | 16,615.35 ns | 5.48 KB |

## Roadmap

Known gaps versus MediatR, with status and priority, are tracked in [ROADMAP.md](ROADMAP.md).

## Contributing

See [CLAUDE.md](CLAUDE.md) (pointed to by [AGENTS.md](AGENTS.md)) for development practices: test-driven development, verification commands, and commit/documentation conventions.

## License

[MIT](LICENSE)
