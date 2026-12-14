# IConduit splits into IPump for pushing and ISprinkler for publishing

`IConduit` carried every push method (`PushAsync`, `PushWithDebugAsync`, `PushObjectAsync`, `PushObjectWithDebugAsync`) and, since ADR-0027, both publish methods (`PublishAsync`, `PublishObjectAsync`). Code that only publishes, such as a domain service raising a notification, had to depend on the whole surface, and a test double for it had to stand in for pushing too. MediatR solves the same problem with `IMediator : ISender, IPublisher`.

Conduit now does the same. `IPump` holds the push methods and `ISprinkler` holds the publish methods. `IConduit : IPump, ISprinkler` declares no members of its own, so existing `IConduit` dependencies, implementations and mocks keep working unchanged. `AddConduit` registers all three, each transient and resolved from the caller's scope as ADR-0017 requires, so a consumer can inject whichever it needs.

The names follow the plumbing metaphor rather than MediatR's. A pump drives a request through one line and gets a response back. A sprinkler spreads one supply to any number of points, and nothing comes back. `ISender` was rejected because `CONTEXT.md` keeps "Send" out of Conduit's vocabulary in favour of "Push", and `IPublisher` because "publisher" is already a term to avoid there, as the name MediatR gives what Conduit calls a Manifold. For the same reason, the internal class that runs a publish is now `Publication`, not `Publisher`.

The one change that breaks existing code: a class that implemented an `IConduit` method explicitly (`Task IConduit.PushAsync…`) must now name the interface that declares it (`IPump.PushAsync…`).
