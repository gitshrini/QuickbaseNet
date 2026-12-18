# Changelog

All notable changes to this project are documented here.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- `QuickbaseDotNet.AI`, a new package with Microsoft.Extensions.AI tools for any `IChatClient`. `AsAITools` gives a model allowlisted reads of apps, tables, records and reports. Upserts and deletes are opt-in and ask for approval by default.
- An agent skill in `skills/quickbasenet` for coding agents.
- `llms.txt` at the repository root.

## [0.3.0] - 2026-12-18

### Added

- `qb.Files`: `DownloadAsync`, `DownloadToAsync`, `UploadAsync` and `DeleteVersionAsync`.
- `Record.GetFile` and `FieldValue.File` for reading and writing file attachment fields.
- `UpsertException` reports what earlier batches saved and where to resume when a batch fails.
- `UpsertOptions.MaxRequestBytes` (default 24,000,000): batches also split by size to stay under Quickbase's 25 MB request limit.
- `FilesClient.MaxFileSize` (17 MiB): larger uploads are refused before sending.
- `QuickbaseOptions.MaxRequestsPerTenSeconds` (default 100): client-side pacing per realm and token.
- `RetryHandler` retries dropped connections for requests that are safe to repeat.
- `UpsertAsync` overloads for `IAsyncEnumerable` sources.
- `UpsertOptions.MaxParallelBatches`, `StartAtRow` and `OnBatchSaved` for parallel imports that resume from a checkpoint.
- `RecordsClient.QueryAllByRecordIdAsync` pages by Record ID# instead of offset, so long reads don't skip records and can resume.

### Changed

- `RetryHandler` retries creates without a merge field and file writes on 429 only, since they could be saved twice after a 502, 503 or 504.
- Connection failures and timeouts in `UpsertAsync` are wrapped in `UpsertException`.
- `QuickbaseException` is no longer sealed.

### Fixed

- The FunctionsSync sample and the sync guide in `skills/quickbasenet` could stop advancing on a real table. Quickbase returns Date Modified rounded down to the second but filters on the stored milliseconds, so a keyset cursor taken from a returned row matched its whole second again. The sync now reads one second at a time by Record ID# and then moves to the next second.

## [0.2.0] - 2026-12-10

### Added

- `FieldsClient.GetAsync(tableId, fieldId)` to fetch one field.
- `ReportsClient.ListAsync` and `GetAsync` for report metadata (`GET /reports` and `GET /reports/{reportId}`).

### Fixed

- The FunctionsSync sample pages by key (Date Modified, Record ID#) instead of by offset. With offset paging, a record edited during a run moved to the end of the sort order and the record behind it could be skipped, after which the watermark moved past it and it was never synced.

### Security

- Updated System.Text.Json to 10.0.16 (CVE-2026-128145, GHSA-jhxf-6qff-p2jg) and the other 10.0.x runtime packages to match.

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

[Unreleased]: https://github.com/gitshrini/QuickbaseNet/compare/v0.3.0...HEAD
[0.3.0]: https://github.com/gitshrini/QuickbaseNet/compare/v0.2.0...v0.3.0
[0.2.0]: https://github.com/gitshrini/QuickbaseNet/compare/v0.1.0...v0.2.0
[0.1.0]: https://github.com/gitshrini/QuickbaseNet/releases/tag/v0.1.0
