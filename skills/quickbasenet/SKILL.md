---
name: quickbasenet
description: Write .NET code against Quickbase with the QuickbaseDotNet SDK (namespace QuickbaseNet). Use when a C# or .NET project reads, writes, syncs or deletes Quickbase records, runs reports, maps tables to classes, registers a Quickbase client in DI or gives an AI chat client Quickbase tools.
license: MIT
metadata:
  package: QuickbaseDotNet
  repository: https://github.com/gitshrini/QuickbaseNet
---

# QuickbaseDotNet

QuickbaseDotNet is a .NET client for the Quickbase REST API v1. The NuGet package is `QuickbaseDotNet` and the namespace is `QuickbaseNet`. It targets `net10.0` and `netstandard2.0`, so it runs on .NET 10, .NET 8 and 9 and .NET Framework 4.6.2 or later.

Use the SDK instead of hand-written `HttpClient` calls to `api.quickbase.com`. It already handles paging, batching, retries, value conversion and error parsing. The hand-written versions of those are where Quickbase integrations usually break.

## Pick the package

| Need | Package |
|---|---|
| Any Quickbase call | `QuickbaseDotNet` |
| ASP.NET Core, Functions or a generic host | add `QuickbaseDotNet.Extensions.DependencyInjection` |
| Give an `IChatClient` or agent Quickbase tools | add `QuickbaseDotNet.AI` |
| Claude Desktop, Copilot or Cursor over MCP | `QuickbaseDotNet.Mcp` (a server, not a library) |

## Create the client

In a host, register it and inject `QuickbaseClient`:

```csharp
builder.Services.AddQuickbase(builder.Configuration.GetSection("Quickbase"));
```

```json
{ "Quickbase": { "Realm": "acme", "UserToken": "from user secrets or Key Vault" } }
```

In a console app or script:

```csharp
var qb = new QuickbaseClient(new QuickbaseOptions { Realm = "acme", UserToken = token });
```

Never put a real token in source or in `appsettings.json` under source control. Read it from user secrets, an environment variable or a vault. `TokenSource` takes an async callback for vaults and is called before each request, so cache inside it.

Operations hang off the client by resource: `qb.Records`, `qb.Reports`, `qb.Apps`, `qb.Tables`, `qb.Fields` and `qb.Files`. Every async method takes a `CancellationToken`; pass it through.

## Field IDs, not labels

Quickbase addresses fields by numeric field ID (fid). Labels change, fids do not. Look fids up with `qb.Fields.ListAsync(tableId)` or in the table's field settings, then hard-code them as constants or in `[Fid]` attributes. Built-in fids are the same in every table:

| Fid | Field | Writable |
|---|---|---|
| 1 | Date Created | no |
| 2 | Date Modified | no |
| 3 | Record ID# | only as the merge field |
| 4 | Record Owner | no |
| 5 | Last Modified By | no |

The app ID and table ID are the strings after `/db/` in a Quickbase URL, for example `bqx7xre7m`.

## Typed mapping

Prefer a `partial` class with `[Fid]` over reading `Record` values by hand:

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

A source generator writes the mapper at compile time, so it is AOT safe. Mark formula, lookup and summary fields `ReadOnly = true` or upserts will fail on them. If the build reports QBN001 to QBN004, fix what it names (usually a missing `partial` or an unsupported property type) instead of switching to `RecordMapper.Reflection<T>()`.

## Read

```csharp
var page = await qb.Records.QueryAsync<Project>(new RecordQuery
{
    From = tableId,
    Where = Filter.Fid(7).Is("Open").And(Filter.Fid(9).Over(1000)),
    SortBy = [Sort.Desc(9)],
}, cancellationToken);
```

To read everything, use `QueryAllAsync` and let it page:

```csharp
await foreach (var project in qb.Records.QueryAllAsync<Project>(new RecordQuery { From = tableId }, cancellationToken))
{
}
```

Do not write your own skip/top loop. Quickbase caps each response by payload size, so a page can hold fewer records than `top` even when more remain. Adding `top` to `skip` every time silently drops records. `QueryAllAsync` advances by the records that actually arrived. `Options.Top` is the page size there, not a total limit; stop early with `break` or `Take`.

Untyped reads return `Record`, a read-only map of fid to `JsonElement`. Use its getters (`GetString`, `GetDecimal`, `GetInt64`, `GetBoolean`, `GetDate`, `GetDateTime`, `Get<T>`). They return null for empty fields and accept numbers sent as strings, which formula fields do.

Saved reports: `qb.Reports.RunAsync(tableId, reportId)` for one page, `RunAllAsync` for all of them.

## Filter

Build where clauses with `Filter` instead of string concatenation. It quotes and escapes values and formats numbers and dates with the invariant culture, so a server in `de-DE` still sends `1234.5`.

```csharp
var where = Filter.All(
    Filter.Fid(7).Is("Open"),
    Filter.Any(Filter.Fid(8).Is("East"), Filter.Fid(8).Is("West")),
    Filter.Fid(2).OnOrAfter(lastSync));
```

The full operator list is in [references/filters.md](references/filters.md). `Filter.Raw("...")` wraps a clause written by hand.

## Write

```csharp
var result = await qb.Records.UpsertAsync(tableId, projects, new UpsertOptions { MergeFieldId = 6 }, cancellationToken);

foreach (var (row, errors) in result.LineErrors)
{
    logger.LogWarning("Row {Row} failed: {Errors}", row, string.Join("; ", errors));
}
```

- Always check `LineErrors`. Quickbase returns 200 when some rows fail.
- Set `MergeFieldId` to a unique field when the source has a natural key. That makes the call safe to retry. Without it, a retried create after a 502 or 504 can insert a duplicate.
- Null properties are skipped so a partial object never blanks fields. Set `WriteNulls = true` only to clear fields on purpose.
- Batching is automatic (`BatchSize`, 1,000 by default) and `LineErrors` row numbers point into the list you passed.
- For loose data use `RecordData`: `new RecordData { [6] = "Depot roof", [10] = new DateOnly(2026, 9, 30) }`.

## Delete

```csharp
var deleted = await qb.Records.DeleteAsync(tableId, Filter.Fid(7).Is("Cancelled"), cancellationToken);
```

An empty where clause throws before anything is sent. Never pass a match-everything filter such as `Filter.Fid(3).Over(0)` unless the user asked to empty the table.

## Errors and retries

Failures throw `QuickbaseException` with `StatusCode`, `QuickbaseMessage`, `Description` and `RequestId` (the `QB-API-RAY` header Quickbase support asks for). Log `RequestId`. 429, 502, 503 and 504 are retried with backoff and `Retry-After` before you see them; do not wrap calls in another retry loop. To use Polly or `AddStandardResilienceHandler`, call `.RemoveRetryHandler()` on the builder `AddQuickbase` returns.

## Incremental sync

Use fid 2 with `OnOrAfter`, not `After`. Store the watermark as the newest Date Modified you read, not the time the job ran. Records edited during the run are then picked up next time instead of lost. [references/sync.md](references/sync.md) has the full pattern.

## AI tools

`QuickbaseDotNet.AI` turns a client into Microsoft.Extensions.AI tools for any `IChatClient`:

```csharp
var tools = qb.AsAITools(new QuickbaseToolOptions { Apps = { appId } });
var answer = await chat.GetResponseAsync(question, new ChatOptions { Tools = tools });
```

It reads only by default and only from the allowlisted apps. `AllowWrites = true` adds upsert and delete tools that require approval. Keep that default unless the user asked for unattended writes.

## Testing

Pass an `HttpClient` with a fake `HttpMessageHandler` to `new QuickbaseClient(httpClient, options)` and return canned Quickbase JSON. Do not call a production realm from unit tests.

## More

- [references/api.md](references/api.md): every public type and method.
- [references/filters.md](references/filters.md): filter operators and how values are formatted.
- [references/sync.md](references/sync.md): watermark sync to SQL or another system.
- README: https://github.com/gitshrini/QuickbaseNet#readme
