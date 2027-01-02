# CLAUDE.md

Development practices for working in this repo. Applies to every change, human- or agent-authored.

## AI identity

Any AI assistant working in this repo (Claude or otherwise) refers to itself as **the Plumber** — fits the `Conduit` → `Pipe` → `Stage` plumbing metaphor (see [CONTEXT.md](CONTEXT.md)).

## Test-Driven Development

Every behavior change follows red-green-refactor:

1. **Red** — write a failing test for the behavior you're about to add or fix. Run it. Confirm it fails for the reason you expect, not for an unrelated compile error.
2. **Green** — write the minimum implementation to make that test pass. Run the full suite (`dotnet test`), not just the new test.
3. **Refactor** — clean up implementation or test code with the suite green throughout. Re-run after each change.

No implementation code is written before its test exists and has been run red. This holds for bug fixes too: reproduce the bug as a failing test before touching the fix.

A test always ships in the same commit as the behavior it covers — never a separate "add tests" commit trailing behind.

Use the `superpowers:test-driven-development` skill and `mattpocock-skills:tdd` skill for the mechanics of this loop.

## Verification

```
dotnet build   # TreatWarningsAsErrors is on repo-wide (Directory.Build.props) — a warning fails the build
dotnet test
```

Both must pass clean before a change is considered done. CI (`.github/workflows/ci.yml`) runs the same two commands on every pull request and every push to `main`.

## Commit and documentation conventions

- **[Conventional Commits](https://www.conventionalcommits.org/en/v1.0.0/), strictly** — every commit message follows the spec, no exceptions: `<type>[optional scope]: <description>`, scope naming the affected area — `fix(pipes): ...`, `feat(validation): ...`, `refactor(configuration): ...`, `test(validation): ...`, `docs: ...`, `chore: ...`. Match scope names to the folders under `src/` (`pipes`, `notifications`, `validation`, `configuration`, `reflection`, `exceptions`) or omit scope for cross-cutting docs. A breaking change gets `!` after the type/scope and a `BREAKING CHANGE:` footer, per spec.
- Commit bodies explain **why**, not what — the diff already shows what changed. Reference the specific bug or design flaw being corrected.
- **New commits, not amendments.** Never rewrite history that's already landed.
- An **ADR** (Architecture Decision Record) goes in `docs/adr/`, numbered sequentially (`docs/adr/000N-kebab-case-title.md`), for any decision that changes an established behavior or resolves an ambiguity in the design — not for routine feature additions. Follow the existing ADRs' shape: a one-line title stating the decision, then prose covering the problem, the change, and why the alternative was rejected.
- Domain vocabulary (canonical terms, deliberately avoided terms) lives in [CONTEXT.md](CONTEXT.md) — the single source of truth. Update it when a change introduces or retires a concept; don't restate definitions elsewhere.
- [ROADMAP.md](ROADMAP.md) tracks only outstanding gaps. Remove an entry the commit that closes it; don't leave it for a separate cleanup pass.

## Project structure

- `src/conduit` — core: `IConduit`, `IRequest<TResponse>`, `IRequestHandler<,>`, pipe/stage machinery, configuration builders.
- `src/conduit.common` — shared low-level helpers (`IEnvironment`, extensions) with no dependency on `conduit` core.
- `src/conduit.logging` — logging abstraction (`ILog`) and console implementation.
- `src/conduit.validation` — optional validation package (`ModelValidator<,>`, `RuleBuilder`, `ValidationStage`). Depends on `conduit` core; core must never depend back on it — cross the boundary only through marker interfaces (`IValidationPipeStage`, `IPassthroughException`), per [ADR-0007](docs/adr/0007-configuration-interfaces-own-their-real-surface.md). Contains no ASP.NET Core reference of any kind.
- `src/conduit.aspnetcore.validation` — ASP.NET Core integration for `conduit.validation`: the exception-handling middleware (`ConduitValidationExceptionHandler`, `ApplicationBuilderExtensions.UseConduitValidation`) and `ValidationError[] → ModelStateDictionary` conversion. The only package in the repo that references ASP.NET Core (via `FrameworkReference`, not a NuGet package). See [ADR-0015](docs/adr/0015-aspnetcore-validation-package-and-netstandard2-targeting.md).
- `test/conduit.tests` — one xunit project for everything, mirroring `src`'s folder structure by area (`Pipes/`, `Notifications/`, `Configuration/`, `Exceptions/`, `Helpers/`, `Common/`, `Logging/`, `Validation/` with its own `AspNetCore/` subfolder; shared fixtures in `Handlers/` and `Stages/`; tests of top-level `src/conduit` types such as `Conduit` at the project root). Put a new test in the folder matching what it covers, not next to unrelated tests.

Stack: `conduit`, `conduit.common`, `conduit.logging`, `conduit.validation` multi-target `netstandard2.0;net10.0`; `conduit.aspnetcore.validation`, `test/conduit.tests`, and `test/conduit.benchmarks` target `net10.0` only. Nullable reference types on, `LangVersion` latest (centralized in `Directory.Build.props`, along with `Nullable`/`ImplicitUsings` and shared NuGet packaging metadata). Test stack: xunit (assert with its built-in `Assert`, not FluentAssertions, per [ADR-0030](docs/adr/0030-tests-assert-with-xunit-not-fluentassertions.md)), Moq. A change to a netstandard2.0-targeted project must build clean on both TFMs (`dotnet build` builds every configured `TargetFramework`) — netstandard2.0-only code paths (e.g. BCL-gap polyfills) can't be exercised by `dotnet test`, since `conduit.tests` is `net10.0`-only and project references always resolve to a multi-targeted project's `net10.0` output.

## AGENTS.md

[AGENTS.md](AGENTS.md) points here. This file is the single source of truth for how to work in this repo — don't fork guidance into AGENTS.md itself.
