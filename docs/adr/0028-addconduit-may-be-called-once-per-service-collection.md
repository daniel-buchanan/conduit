# AddConduit may be called once per service collection

`AddConduit` registers Conduit's defaults (`IConduit`, the logger, the pipe configuration registry, the default `SequentialManifold`) and then whatever its configuration callback adds. Calling it a second time on the same service collection used to work silently and do damage: the second call re-added the defaults after the first call's choices, and Microsoft DI resolves the last registration. A `UseManifold<ConcurrentManifold>()` from the first call was quietly replaced by `SequentialManifold`, and a second, empty `IPipeConfigurationRegistry` hid the pipes the first call registered. Nothing failed until a publish ran sequentially or a push couldn't find its pipe, far from the cause.

`AddConduit` now throws `ConduitAlreadyRegisteredException` when it has already run on the collection, on both overloads. It records that with a private marker registration rather than looking for `IConduit`, so a caller who registers their own `IConduit` (a decorator or a test double) before calling `AddConduit` is not mistaken for a second call. Configure everything in one call.

Two alternatives were rejected. Registering the defaults with `TryAdd` would keep the first call's manifold, but a second call's own `UseManifold` would then be ignored instead, and its pipes would still land in a separate registry. Merging two calls' configuration into one would mean making the registry, the default stages and the manifold choice all mergeable, for a pattern nobody needs: one `AddConduit` call can already register everything, including from several assemblies.

This changes established behaviour for anyone who called `AddConduit` twice, even if the second call happened to do no harm.
