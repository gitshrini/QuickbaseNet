# QuickbaseNet

A .NET client for the Quickbase REST API v1 with typed record mapping, automatic paging, batched upserts and retries.

[![Build](https://github.com/gitshrini/QuickbaseNet/actions/workflows/ci.yml/badge.svg)](https://github.com/gitshrini/QuickbaseNet/actions/workflows/ci.yml)
[![NuGet](https://img.shields.io/nuget/v/QuickbaseDotNet.svg)](https://www.nuget.org/packages/QuickbaseDotNet)
[![Downloads](https://img.shields.io/nuget/dt/QuickbaseDotNet.svg)](https://www.nuget.org/packages/QuickbaseDotNet)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

Unofficial library. Not affiliated with Quickbase, Inc.

```bash
dotnet add package QuickbaseDotNet
```

The package is `QuickbaseDotNet` and the namespace is `QuickbaseNet`.

## Why use it

Calling the Quickbase API with `HttpClient` is easy until the table gets big. These are the problems this library solves so you don't have to:

- **Records go missing on large tables.** Quickbase caps each response by size, so a page can hold fewer records than you asked for even when more remain. Paging by `top` skips the rest without an error. `QueryAllAsync` pages by what actually arrived. See [Paging](#paging).
- **Upsert errors point at the wrong row.** Quickbase numbers line errors per request, so in batched writes the row numbers stop matching your input. The client renumbers them against your full list. See [Upserts](#upserts).
- **429s and gateway errors.** Retries honor `Retry-After`, back off with jitter and resend the same body. See [Retries](#retries).
- **Field IDs everywhere.** Put `[Fid(6)]` on a property and a source generator writes the mapping at build time, with no reflection, so it works under trimming and Native AOT. See [Typed mapping](#typed-mapping).
- **Old projects.** It targets `netstandard2.0`, so it runs on .NET Framework 4.6.2 and later as well as .NET 10.

The older Quickbase C# SDK targets the XML API and is no longer maintained. This library uses the REST API (v1).

## Quick start

```csharp
using QuickbaseNet;

var qb = new QuickbaseClient(new QuickbaseOptions { Realm = "acme", UserToken = token });

var page = await qb.Records.QueryAsync(new RecordQuery
{
    From = "bqx7xre7m",
    Select = [3, 6, 7],
    Where = Filter.Fid(7).Is("Open").And(Filter.Fid(9).Over(1000)),
    SortBy = [Sort.Asc(6)],
});

foreach (var record in page.Records)
{
    Console.WriteLine($"{record.Rid}: {record.GetString(6)} ({record.GetDecimal(9):C})");
}
```

Operations are grouped by resource: `qb.Records`, `qb.Reports`, `qb.Apps`, `qb.Tables`, `qb.Fields` and `qb.Files`. Every async method takes a `CancellationToken`.

A `Record` is a read-only map of fid to `JsonElement` with the `{"value": ...}` wrapper already removed. The getters (`GetString`, `GetDecimal`, `GetInt64`, `GetBoolean`, `GetDate`, `GetDateTime` and `Get<T>`) return null for empty fields and accept numbers that Quickbase sends as strings, which formula fields often do.

## Typed mapping

Put `[Fid]` on the properties of a partial class:

```csharp
public sealed partial class Project
{
    [Fid(3)] public long Rid { get; set; }
    [Fid(6)] public string? Name { get; set; }
    [Fid(7)] public string? Status { get; set; }
    [Fid(9)] public decimal Budget { get; set; }
    [Fid(10)] public DateOnly? Due { get; set; }
    [Fid(12, ReadOnly = true)] public decimal? Spent { get; set; }
}
```

A source generator in the package writes the mapping code at compile time, so there is no reflection at runtime and the mapping works under trimming and Native AOT. The generic overloads select the mapped fids for you:

```csharp
var open = await qb.Records.QueryAsync<Project>(new RecordQuery { From = tableId, Where = Filter.Fid(7).Is("Open") });

await foreach (var project in qb.Records.QueryAllAsync<Project>(new RecordQuery { From = tableId }))
{
    Console.WriteLine($"{project.Name} is due {project.Due}");
}
```

`ReadOnly = true` fields are read but never written, which is what you want for lookups, formulas and summaries.

If a type cannot get a generated mapper you get a build warning that says why (QBN001 to QBN004): the type is not partial, a property type has no conversion or the type has no public parameterless constructor. For those cases there is a reflection fallback. It is marked `[RequiresUnreferencedCode]` so the trimmer tells you when you use it:

```csharp
var mapper = RecordMapper.Reflection<LegacyProject>();
var page = await qb.Records.QueryAsync(new RecordQuery { From = tableId }, mapper);
```

On a 1,000 record benchmark the generated mapper reads about twice as fast as the reflection one and allocates about 40% less. Run `benchmarks/QuickbaseNet.Benchmarks` to see numbers for your machine.

## Paging

`QueryAllAsync` returns `IAsyncEnumerable<Record>` and fetches pages as you enumerate:

```csharp
var query = new RecordQuery
{
    From = tableId,
    Where = Filter.Fid(2).OnOrAfter(DateTimeOffset.UtcNow.AddDays(-1)),
    Options = new QueryOptions { Top = 500 },
};

await foreach (var record in qb.Records.QueryAllAsync(query))
{
    Console.WriteLine(record.Rid);
}
```

`Top` is the page size here, not a limit on the total. Quickbase caps each response by payload size as well, so a page can come back with fewer records than you asked for even when more remain. The pager moves `skip` forward by the number of records that actually arrived and stops when it reaches `totalRecords` or gets an empty page. Code that adds `top` to `skip` on every request silently drops records on wide tables; this is the most common bug in hand-written Quickbase paging.

Reports page the same way:

```csharp
await foreach (var record in qb.Reports.RunAllAsync(tableId, reportId: "7", pageSize: 1000))
{
    Console.WriteLine(record.GetString(6));
}
```

### Large tables and long reads

Offset paging has two weaknesses on a table with hundreds of thousands of records. If a record ahead of the cursor is deleted or stops matching the filter while you read, every later record shifts back by one and the record at the page boundary is skipped. And each page deep into the table costs Quickbase more. `QueryAllByRecordIdAsync` pages by key instead: it sorts by Record ID# and asks for the records after the last one it returned.

```csharp
long lastRid = 0;
await foreach (var record in qb.Records.QueryAllByRecordIdAsync(new RecordQuery { From = tableId, Select = [6, 7] }))
{
    Console.WriteLine(record.GetString(6));
    lastRid = record.Rid!.Value;
}
```

Records come back in Record ID# order, so `SortBy` and `GroupBy` must be null, and fid 3 is added to `Select`. Save `lastRid` as you go and pass it as `afterRecordId` to pick a stopped read up where it left off. A typed overload `QueryAllByRecordIdAsync<T>` maps as you read.

## Upserts

```csharp
var result = await qb.Records.UpsertAsync(tableId,
[
    new RecordData { [6] = "Bridge retrofit", [7] = "Open", [9] = 125_000m, [10] = new DateOnly(2026, 9, 30) },
    new RecordData { [6] = "Depot roof", [7] = "Planned" },
],
new UpsertOptions { MergeFieldId = 6, FieldsToReturn = [3] });

Console.WriteLine($"{result.CreatedRecordIds.Count} created, {result.UpdatedRecordIds.Count} updated");
foreach (var (row, errors) in result.LineErrors)
{
    Console.WriteLine($"Row {row}: {string.Join("; ", errors)}");
}
```

Typed objects work too: `await qb.Records.UpsertAsync(tableId, projects)`.

What the client does for you:

- Records go out in batches of up to `BatchSize` (1,000 by default) and the results are merged. A batch is also sent early when the next row would take the request over `MaxRequestBytes` (24,000,000 by default), because Quickbase rejects upserts over 25 MB. Wide rows and file attachments split themselves without tuning.
- `LineErrors` row numbers point into the list you passed in. Quickbase numbers them per request, so without renumbering an error in the third batch would claim to be row 2.
- Null values are skipped so a partly filled object never blanks out fields. Set `WriteNulls = true` to clear fields on purpose.
- Fids 1, 2, 4 and 5 (Date Created, Date Modified, Record Owner, Last Modified By) are never sent.
- Record ID# (fid 3) is only sent when it is the merge field, either because `MergeFieldId` is 3 or because no merge field is set and the table's key field applies.
- Dates are written as `yyyy-MM-dd` and date/times as ISO 8601 in UTC.

### When a batch fails

If a batch fails part way through a large write, `UpsertAsync` throws `UpsertException`, a `QuickbaseException` that also says what was already saved and where to pick up:

```csharp
var rows = projects.Select(p => new RecordData { [6] = p.Name, [7] = p.Status }).ToList();
try
{
    await qb.Records.UpsertAsync(tableId, rows, new UpsertOptions { MergeFieldId = 6 });
}
catch (UpsertException ex)
{
    Console.WriteLine($"{ex.Completed.CreatedRecordIds.Count} records saved before rows {ex.FailedRowIndex + 1}-{ex.FailedRowIndex + ex.FailedRowCount} failed");
    if (!ex.OutcomeUnknown)
    {
        // Quickbase rejected the batch and saved none of it, so this is safe even without a merge field.
        await qb.Records.UpsertAsync(tableId, rows.Skip(ex.FailedRowIndex), new UpsertOptions { MergeFieldId = 6 });
    }
}
```

Rows before `FailedRowIndex` were saved and rows after the failed batch were never sent. `OutcomeUnknown` is true when the connection dropped or a gateway answered 502, 503 or 504, in which case the failed batch may or may not have been saved. Resending it is safe with a merge field. Without one, look the batch's records up first or they may be created twice. Connection failures and timeouts are wrapped the same way; your own cancellation is not.

### Large imports

For hundreds of thousands of rows, stream the input instead of loading it, run a few batches at once and save a checkpoint after each batch so a crash costs one batch, not the whole run:

```csharp
var checkpoint = File.Exists("import.checkpoint") ? int.Parse(File.ReadAllText("import.checkpoint")) : 0;

await qb.Records.UpsertAsync(tableId, ReadRowsAsync("projects.csv"), new UpsertOptions
{
    MergeFieldId = 6,
    MaxParallelBatches = 3,
    StartAtRow = checkpoint,
    OnBatchSaved = (saved, ct) => File.WriteAllTextAsync("import.checkpoint", saved.NextRow.ToString(), ct),
});

static async IAsyncEnumerable<RecordData> ReadRowsAsync(string path)
{
    await foreach (var line in File.ReadLinesAsync(path))
    {
        var cells = line.Split(',');
        yield return new RecordData { [6] = cells[0], [7] = cells[1] };
    }
}
```

- `UpsertAsync` takes an `IAsyncEnumerable<RecordData>` (or of a mapped type), so only the batches in flight are held in memory.
- `MaxParallelBatches` keeps that many requests running. It needs `MergeFieldId`, because parallel batches finish out of order and a resumed run may resend rows that were already saved. Pacing still applies, so the token stays under its rate limit.
- `OnBatchSaved` is called in input order and never concurrently. `NextRow` means every row before it is saved, even when a later batch finished first.
- `StartAtRow` skips that many input rows, so row numbers in `LineErrors` and `UpsertException` keep referring to the full file.

Writing 500,000 rows of 20 fields takes about 4 seconds of client time and under 100 MB of memory; the rest is Quickbase. At 100 requests per 10 seconds, 500 batches of 1,000 rows need at least 50 seconds.

## Deletes

```csharp
var deleted = await qb.Records.DeleteAsync(tableId, Filter.Fid(7).Is("Cancelled").And(Filter.Fid(2).Before(new DateOnly(2024, 1, 1))));
```

An empty where clause throws `ArgumentException` before anything is sent. If you really want to empty a table, say so with a filter like `Filter.Fid(3).Over(0)`.

## File attachments

Quickbase sends and receives file contents as base64 text. `qb.Files` encodes and decodes for you, so you only deal with bytes and streams.

Queries return the attachment's metadata, not its contents. `GetFile` reads it, and the version number tells the download which file to fetch:

```csharp
var page = await qb.Records.QueryAsync(new RecordQuery { From = tableId, Select = [3, 8], Where = Filter.Fid(8).IsNotBlank() });

foreach (var record in page.Records)
{
    if (record.GetFile(8)?.Latest is { } latest)
    {
        await using var file = File.Create(Path.Combine("downloads", latest.FileName));
        await qb.Files.DownloadToAsync(tableId, record.Rid!.Value, fieldId: 8, latest.VersionNumber, file);
    }
}
```

`DownloadToAsync` decodes the response as it arrives, so memory use stays flat for large files. `DownloadAsync` returns the bytes and the file name from the `Content-Disposition` header when you want the whole file in memory.

Upload to an existing record with `UploadAsync`. Each upload adds a new version and keeps the old ones:

```csharp
await using var pdf = File.OpenRead("quote.pdf");
var attachment = await qb.Files.UploadAsync(tableId, recordId: 12, fieldId: 8, "quote.pdf", pdf);
Console.WriteLine($"Stored as version {attachment?.Latest?.VersionNumber}");
```

The upload merges on Record ID#, so a record that does not exist throws `QuickbaseException` instead of creating a new one. To attach files while creating or updating records in bulk, put `FieldValue.File` in the upsert:

```csharp
await qb.Records.UpsertAsync(tableId,
[
    new RecordData { [6] = "Depot roof", [8] = FieldValue.File("plan.pdf", await File.ReadAllBytesAsync("plan.pdf")) },
]);
```

Quickbase takes a file only inside an upsert body, which is capped at 25 MB, and the REST API has no chunked upload. Base64 makes a file a third larger, so `FilesClient.MaxFileSize` (17 MiB) is the largest file that fits. `UploadAsync` refuses a bigger file before sending anything, and a stream that cannot report its length is read only until it passes the limit. In bulk upserts, rows with files get their own smaller batches automatically, and a single row that cannot fit throws `UpsertException` after the rows before it are saved. `DeleteVersionAsync` removes a single version.

## Filters

`Filter` builds Quickbase query strings and converts to `string` wherever a where clause is expected.

```csharp
var where = Filter.All(
    Filter.Fid(7).Is("Open"),
    Filter.Any(Filter.Fid(8).Is("East"), Filter.Fid(8).Is("West")),
    Filter.Fid(9).AtLeast(1000));
// {7.EX.'Open'}AND({8.EX.'East'}OR{8.EX.'West'})AND{9.GTE.'1000'}
```

| Method | Operator | Method | Operator |
|---|---|---|---|
| `Is` | EX | `IsNot` | XEX |
| `Contains` | CT | `DoesNotContain` | XCT |
| `StartsWith` | SW | `DoesNotStartWith` | XSW |
| `Has` | HAS | `DoesNotHave` | XHAS |
| `Under` | LT | `AtMost` | LTE |
| `Over` | GT | `AtLeast` | GTE |
| `Before` | BF | `OnOrBefore` | OBF |
| `After` | AF | `OnOrAfter` | OAF |
| `InRange` | IR | `NotInRange` | XIR |
| `TrueValue` | TV | `IsChecked` / `IsUnchecked` | EX 'true' / 'false' |
| `IsBlank` | EX '' | `IsNotBlank` | XEX '' |

Mixed groups get parentheses, chains of the same joiner stay flat and `Filter.Raw("...")` wraps anything you wrote by hand. Numbers and dates are formatted with the invariant culture, so a server running in `de-DE` still sends `1234.5` and single quotes in values are escaped.

## Dependency injection

```bash
dotnet add package QuickbaseDotNet.Extensions.DependencyInjection
```

```csharp
builder.Services.AddQuickbase(builder.Configuration.GetSection("Quickbase"));
```

```json
{
  "Quickbase": {
    "Realm": "acme",
    "UserToken": "b1234_xyz",
    "Retry": { "MaxRetries": 5 }
  }
}
```

Options are validated at startup, so a missing realm or token fails the host instead of the first request. The client comes from `IHttpClientFactory` with `RetryHandler` attached. Inject `QuickbaseClient` anywhere.

For more than one realm, register names and resolve them as keyed services or through `QuickbaseClientFactory`:

```csharp
builder.Services.AddQuickbase("east", builder.Configuration.GetSection("Quickbase:East"));
builder.Services.AddQuickbase("west", builder.Configuration.GetSection("Quickbase:West"));

public sealed class Reconciler([FromKeyedServices("east")] QuickbaseClient east, [FromKeyedServices("west")] QuickbaseClient west);
```

`AddQuickbase` returns the `IHttpClientBuilder`, so you can replace the built-in retries with Microsoft.Extensions.Http.Resilience:

```csharp
builder.Services.AddQuickbase(builder.Configuration.GetSection("Quickbase"))
    .RemoveRetryHandler()
    .AddStandardResilienceHandler();
```

To pull the token from somewhere else at runtime, set `TokenSource`. It is called before each request, so cache inside it:

```csharp
builder.Services.AddOptions<QuickbaseOptions>()
    .Configure<VaultToken>((options, vault) => options.TokenSource = vault.GetAsync);
```

## Azure Functions sample

[`samples/FunctionsSync`](samples/FunctionsSync) is an isolated worker app on .NET 10. A timer trigger runs every 15 minutes, reads the projects changed since the last run and merges them into Azure SQL. The Function App's managed identity reads the Quickbase token from Key Vault and signs in to Azure SQL, so no secret sits in app settings.

Two files are worth reading. `VaultToken.cs` caches the secret for ten minutes so rotation needs no restart. `SyncProjects.cs` pages by key rather than by offset and explains why. An edit made while the sync reads moves a record to the end of the Date Modified order, so offset paging would skip the record behind it for good. Because Quickbase returns Date Modified rounded down to the second, the key is a whole second plus Record ID#. `sql/schema.sql` has the tables.

## Observability

Every call starts an `Activity` from the `QuickbaseNet` source with `quickbase.realm`, `quickbase.operation` and `quickbase.table.id` tags. The `QuickbaseNet` meter publishes:

| Instrument | Type | Unit |
|---|---|---|
| `quickbase.client.request.duration` | Histogram | s |
| `quickbase.client.retries` | Counter | {retry} |
| `quickbase.client.records.returned` | Counter | {record} |

```csharp
builder.Services.AddOpenTelemetry()
    .WithTracing(t => t.AddSource(QuickbaseTelemetry.ActivitySourceName))
    .WithMetrics(m => m.AddMeter(QuickbaseTelemetry.MeterName));
```

Logs go through `ILogger` with the `QuickbaseNet` category. Requests log at Debug, retries at Information and failures at Warning. Tokens are never logged.

## Error handling

Any non-success response becomes a `QuickbaseException`:

```csharp
try
{
    await qb.Records.QueryAsync(new RecordQuery { From = tableId, Where = "{99.EX.'x'}" });
}
catch (QuickbaseException ex) when (ex.StatusCode == HttpStatusCode.BadRequest)
{
    Console.WriteLine($"{ex.QuickbaseMessage}: {ex.Description} (ray {ex.RequestId})");
}
```

`RequestId` is the `QB-API-RAY` header, which Quickbase support asks for. `ResponseBody` holds the raw body. Gateways in front of Quickbase sometimes answer with HTML instead of JSON; those bodies are kept as text and `QuickbaseMessage` falls back to the HTTP reason phrase.

## Retries

`RetryHandler` retries 429, 502, 503 and 504. It honors `Retry-After` in either the seconds or the date form. Without that header it waits `BaseDelay * 2^(attempt - 1)`, capped at `MaxDelay`, then picks a random point in the upper half of that window so a burst of throttled clients does not retry in lockstep. Request bodies are buffered so every attempt sends the same bytes. A connection that drops before any response arrives is retried with the same backoff, for requests that are safe to repeat. Waits go through `TimeProvider`, which is how the tests check timing without sleeping.

A POST that hit a 502, 503 or 504 may have been processed before the gateway gave up, so the client only repeats writes that are safe to repeat. Upserts with a merge field, and updates where every row has Record ID#, are retried like any other request. Upserts that would create records without a merge field, and anything that writes a file (each write adds a version), are retried on 429 only, which Quickbase sends before doing any work. If you replace `RetryHandler` with your own pipeline, it does not see this distinction.

## Rate limits

Quickbase allows 100 requests per 10 seconds per user token and answers 429 past that. The client paces itself to `MaxRequestsPerTenSeconds`, counted across every `QuickbaseClient` in the process that uses the same realm and token, so parallel jobs wait their turn instead of collecting 429s. Lower it when other processes or integrations use the same token, since the client cannot see their requests. A 429 that still gets through is retried as above.

## Options

| Option | Default | Notes |
|---|---|---|
| `Realm` | required | `acme` or `acme.quickbase.com` |
| `UserToken` | | Sent as `QB-USER-TOKEN` |
| `TempToken` | | Sent as `QB-TEMP-TOKEN` |
| `TokenSource` | | Async callback for tokens from a vault. Set exactly one of the three token options |
| `UserAgent` | | Your app's product token, sent before `QuickbaseNet/{version}` |
| `BaseAddress` | `https://api.quickbase.com/v1/` | Change only for a proxy |
| `Timeout` | 100 s | Applies when the client creates its own `HttpClient` or comes from DI |
| `MaxRequestsPerTenSeconds` | 100 | Client-side pacing, shared by every client in the process with the same realm and token. Zero turns it off |
| `Retry.MaxRetries` | 3 | Zero turns retries off |
| `Retry.BaseDelay` | 1 s | First backoff step |
| `Retry.MaxDelay` | 30 s | Cap for backoff and for `Retry-After` |

## Supported frameworks

The packages target `net10.0` and `netstandard2.0`. That covers .NET 10 and later, the .NET 8 and 9 runtimes through netstandard2.0 and .NET Framework 4.6.2 and later. The `net10.0` build is trimmable and Native AOT compatible. Generated mapping code compiles as C# 7.3, so it works in old-style .NET Framework projects too.

## Roadmap

- Field and table management endpoints (create, update, delete)
- Temporary token exchange through `/auth/temporary`
- Formula evaluation through `/formula/run`

## Building

```bash
dotnet build
dotnet test
dotnet pack -c Release -o artifacts
```

Integration tests run against a real realm only when `QB_REALM`, `QB_TOKEN` and `QB_TABLE_ID` are set and skip otherwise. Set `QB_ALLOW_WRITES=1` as well to run the test that creates and deletes a record.

Every C# block in this README is compiled by `tests/ReadmeSnippets` on each build, so the examples cannot drift from the API.

See [CONTRIBUTING.md](CONTRIBUTING.md) before opening a pull request.
