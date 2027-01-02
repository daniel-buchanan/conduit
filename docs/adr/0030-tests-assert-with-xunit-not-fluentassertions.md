# Tests assert with xunit's Assert, not FluentAssertions

The test project has used two assertion styles side by side. Older tests use FluentAssertions (`result.Should().Be(...)`), while newer ones, such as `AddConduitTwiceTests` and `PumpAndSprinklerTests`, use xunit's built-in `Assert`. Nothing said which one a new test should use, so each author picked one, and some files now mix both.

New tests use xunit's `Assert` only. Existing FluentAssertions tests move to `Assert` over time, and the `FluentAssertions` package reference is removed once none are left (tracked in `ROADMAP.md`). Until then, a test that is being changed for another reason may keep its current style; a new test file may not use FluentAssertions.

The main reason is licensing. FluentAssertions 8, the version the repo pins in `Directory.Packages.props`, moved to a commercial licence that requires a paid licence for commercial use. Staying free means pinning to 7.x for good and never taking another update. xunit's `Assert` ships with the test framework the repo already depends on, needs no extra package, and covers everything these tests check: equality, types, collections, and thrown exceptions through `Assert.Throws`/`Assert.ThrowsAsync`.

Keeping FluentAssertions as the standard and pinning it to 7.x was rejected, because it keeps a frozen dependency only for readability. Switching to another fluent library such as Shouldly was also rejected: it would be a second migration of the same size, for a style preference and not a missing capability.
