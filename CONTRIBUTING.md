# Contributing

Thanks for taking the time. Bug reports with a failing request (token removed) are the most useful thing you can send.

## Building

You need the .NET 10 SDK. Everything else restores from NuGet.

```bash
dotnet build
dotnet test
```

The build treats warnings as errors on both target frameworks, so a change that compiles on `net10.0` but warns on `netstandard2.0` fails CI. Run a full `dotnet build` before pushing.

Integration tests skip unless `QB_REALM`, `QB_TOKEN` and `QB_TABLE_ID` point at a realm you can use. Use a test app. `QB_ALLOW_WRITES=1` lets one test create and delete a record.

## Public API

Public members are tracked in `PublicAPI.Unshipped.txt` next to each project. When you add or change one, the build fails with RS0016 or RS0017 until the file matches. The IDE code fix updates it for you. Members that only exist on `net10.0` go in `src/QuickbaseNet/PublicAPI/net10.0/`.

Breaking changes need a reason in the pull request and an entry under "Changed" or "Removed" in `CHANGELOG.md`.

## Source generator

Generated code has to compile as C# 7.3 because .NET Framework projects still default to it. `GeneratorTests` checks that. New diagnostics go in `AnalyzerReleases.Unshipped.md`.

## Pull requests

- One change per pull request.
- Add a test that fails without your change.
- Unit tests never call a real realm. Use `FakeHandler`.
- Add a line to `CHANGELOG.md` under Unreleased.

## Releases

Maintainers tag `vX.Y.Z` on main. MinVer takes the version from the tag and the release workflow publishes to NuGet.
