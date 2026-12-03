# Contributing to QuickbaseNet

First off, thank you for considering a contribution. Bug reports, fixes, docs and new endpoints are all welcome.

If you are planning something larger than a small fix, please open an issue first so we can agree on the approach before you put time into it.

## Reporting bugs

Open an issue using the bug report template and include:

- the package version and runtime (for example .NET 10 or .NET Framework 4.8)
- a short code sample that shows the problem
- the exception message and `QuickbaseException.RequestId` if you have one

Please remove user tokens and any realm or table names you don't want made public. If you think you have found a security issue, don't open an issue. Follow [SECURITY.md](SECURITY.md) instead.

## Suggesting features

Feature requests are tracked as issues too. Tell us what you are trying to do in Quickbase and where the library gets in the way. A use case is more helpful than a proposed API.

## Development setup

You will need the [.NET 10 SDK](https://dotnet.microsoft.com/download). Everything else comes from NuGet.

```bash
git clone https://github.com/gitshrini/QuickbaseNet.git
cd QuickbaseNet
dotnet build
dotnet test
```

The solution builds for `net10.0` and `netstandard2.0` with warnings treated as errors. Code that is fine on one target can still fail on the other, so build the whole solution before you push.

### Integration tests

Integration tests are skipped by default. To run them against your own realm, set these environment variables:

| Variable | Value |
| --- | --- |
| `QB_REALM` | your realm, such as `acme` |
| `QB_TOKEN` | a user token for a test app |
| `QB_TABLE_ID` | a table in that app |
| `QB_ALLOW_WRITES` | `1` to allow the one test that creates and deletes a record |

Please use a test app and never a production one.

## Making changes

### Coding style

The repo has an `.editorconfig` and the analyzers run on every build, so your IDE should pick up the conventions automatically. You can also run `dotnet format` before committing.

### Public API changes

Public members are tracked in the `PublicAPI.Unshipped.txt` file in each project. If you add or change a public member, the build will fail with RS0016 or RS0017 until that file is updated. The IDE code fix does this for you. Members that only exist on `net10.0` go in `src/QuickbaseNet/PublicAPI/net10.0/`.

Breaking changes need a good reason. Please explain it in the pull request.

### Source generator

The code the generator produces must compile as C# 7.3, because that is still the default for .NET Framework projects. `GeneratorTests` covers this. New diagnostics need an entry in `AnalyzerReleases.Unshipped.md`.

## Submitting a pull request

1. Fork the repo and create a branch from `main`.
2. Make your change and add a test that fails without it. Unit tests should use `FakeHandler` and never call a real realm.
3. Add a line under "Unreleased" in `CHANGELOG.md`.
4. Make sure `dotnet build` and `dotnet test` pass.
5. Open the pull request and fill in the template.

Keep each pull request to one change where you can. Small pull requests are much quicker to review.

## Releases

Releases are cut by the maintainer. Creating a `vX.Y.Z` release on GitHub runs the release workflow, which builds, tests and publishes the packages to NuGet.

## License

By contributing, you agree that your contributions will be licensed under the [MIT License](LICENSE).
