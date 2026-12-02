# Changelog

All notable changes to this project are documented here.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.1.0] - 2026-12-02

First release, published as `QuickbaseDotNet` and `QuickbaseDotNet.Extensions.DependencyInjection`.

### Added

- `QuickbaseClient` with `Records`, `Reports`, `Apps`, `Tables` and `Fields` operations.
- User token, temporary token and async token source authentication.
- `Records.QueryAllAsync` and `Reports.RunAllAsync` that page by records received, so short pages never skip data.
- Batched upserts with line errors renumbered against the full input.
- `Records.DeleteAsync` that refuses an empty where clause.
- `Filter` builder covering every Quickbase query operator.
- `[Fid]` mapping with a source generator, a reflection fallback and analyzer warnings QBN001 to QBN004.
- `RetryHandler` for 429, 502, 503 and 504 with Retry-After support.
- `QuickbaseException` with the Quickbase message, description, raw body and QB-API-RAY request ID.
- Tracing through the `QuickbaseNet` ActivitySource and metrics through the `QuickbaseNet` meter.
- `QuickbaseNet.Extensions.DependencyInjection` with options validation, named and keyed clients and `RemoveRetryHandler`.

[Unreleased]: https://github.com/gitshrini/QuickbaseNet/compare/v0.1.0...HEAD
[0.1.0]: https://github.com/gitshrini/QuickbaseNet/releases/tag/v0.1.0
