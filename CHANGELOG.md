# Changelog

All notable changes to this project are documented here.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- `qb.Files` for file attachments: `DownloadAsync`, `DownloadToAsync` (decodes base64 as it streams), `UploadAsync` and `DeleteVersionAsync`.
- `Record.GetFile(fid)` and `Record.Get<FileAttachment>` read attachment metadata (URL and versions) from query and report results.
- `FieldValue.File(fileName, bytes)` attaches a file inside any upsert.
- `UpsertException`, thrown when an upsert batch fails. It derives from `QuickbaseException` and adds `Completed` (what earlier batches saved), `FailedRowIndex`, `FailedRowCount` and `OutcomeUnknown`, so a large write can resume without creating records twice.
- `UpsertOptions.MaxRequestBytes` (default 24,000,000). Batches split by size as well as row count, so wide rows and file attachments stay under Quickbase's 25 MB request limit. A single row that cannot fit throws `UpsertException` after earlier rows are saved.
- `FilesClient.MaxFileSize` (17 MiB). `UploadAsync` refuses larger files before sending, and stops reading an unseekable stream once it passes the limit.
- `QuickbaseOptions.MaxRequestsPerTenSeconds` (default 100) paces requests per realm and token across every client in the process, matching Quickbase's documented limit.
- `RetryHandler` retries dropped connections (`HttpRequestException`) for requests that are safe to repeat.
- `UpsertAsync` overloads that take `IAsyncEnumerable<RecordData>` or `IAsyncEnumerable<T>`, so large imports stream instead of loading the whole input.
- `UpsertOptions.MaxParallelBatches` (requires `MergeFieldId`), `StartAtRow` and `OnBatchSaved` with `UpsertCheckpoint`, for parallel writes that can resume after a crash from the last saved row.
- `RecordsClient.QueryAllByRecordIdAsync` pages by Record ID# instead of by offset, so long reads of large tables cannot skip records when others are deleted or change mid-read, and can resume with `afterRecordId`.
- `QuickbaseDotNet.AI`, a new package with Microsoft.Extensions.AI tools for any `IChatClient`. `AsAITools` gives a model allowlisted reads of apps, tables, records and reports. Upserts and deletes are opt-in and ask for approval by default.
- An agent skill in `skills/quickbasenet` for Claude Code, GitHub Copilot and other coding agents, installable as a Claude Code plugin.
- `llms.txt` at the repository root.

### Changed

- `RetryHandler` no longer repeats a write that could save data twice after a 502, 503 or 504: upserts that create records without a merge field, and file writes. These are still retried on 429. Queries, deletes, merges and updates by Record ID# retry as before.
- Connection failures and timeouts during `UpsertAsync` now surface as `UpsertException` with the original exception as `InnerException`, instead of a bare `HttpRequestException` or `TaskCanceledException`.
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

[Unreleased]: https://github.com/gitshrini/QuickbaseNet/compare/v0.2.0...HEAD
[0.2.0]: https://github.com/gitshrini/QuickbaseNet/compare/v0.1.0...v0.2.0
[0.1.0]: https://github.com/gitshrini/QuickbaseNet/releases/tag/v0.1.0
