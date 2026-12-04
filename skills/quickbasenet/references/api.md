# API reference

Namespace `QuickbaseNet` unless noted. Every async method also takes a trailing `CancellationToken`.

## QuickbaseClient

```csharp
new QuickbaseClient(QuickbaseOptions options, ILoggerFactory? loggerFactory = null, TimeProvider? timeProvider = null)
new QuickbaseClient(HttpClient httpClient, QuickbaseOptions options, ILoggerFactory? loggerFactory = null, TimeProvider? timeProvider = null)
```

| Property | Type |
|---|---|
| `Records` | `RecordsClient` |
| `Reports` | `ReportsClient` |
| `Apps` | `AppsClient` |
| `Tables` | `TablesClient` |
| `Fields` | `FieldsClient` |

## QuickbaseOptions

| Property | Default | Notes |
|---|---|---|
| `Realm` | required | `acme` or `acme.quickbase.com` |
| `UserToken` | | Sent as `QB-USER-TOKEN` |
| `TempToken` | | Sent as `QB-TEMP-TOKEN` |
| `TokenSource` | | `Func<CancellationToken, ValueTask<QuickbaseToken>>`, called before each request. Return `QuickbaseToken.User(...)` or `QuickbaseToken.Temporary(...)` |
| `UserAgent` | | Your product token, sent before `QuickbaseNet/{version}` |
| `BaseAddress` | `https://api.quickbase.com/v1/` | |
| `Timeout` | 100 s | |
| `Retry.MaxRetries` | 3 | 0 turns retries off |
| `Retry.BaseDelay` | 1 s | |
| `Retry.MaxDelay` | 30 s | |

Set exactly one of `UserToken`, `TempToken` and `TokenSource`.

## RecordsClient

| Method | Returns |
|---|---|
| `QueryAsync(RecordQuery)` | `Task<RecordPage<Record>>` |
| `QueryAsync<T>(RecordQuery)` | `Task<RecordPage<T>>`, `T` has a generated mapper |
| `QueryAsync<T>(RecordQuery, RecordMapper<T>)` | `Task<RecordPage<T>>` |
| `QueryAllAsync(RecordQuery)` | `IAsyncEnumerable<Record>`, pages for you |
| `QueryAllAsync<T>(RecordQuery)` | `IAsyncEnumerable<T>` |
| `QueryAllAsync<T>(RecordQuery, RecordMapper<T>)` | `IAsyncEnumerable<T>` |
| `UpsertAsync(string tableId, IEnumerable<RecordData>, UpsertOptions?)` | `Task<UpsertResult>` |
| `UpsertAsync<T>(string tableId, IEnumerable<T>, UpsertOptions?)` | `Task<UpsertResult>` |
| `UpsertAsync<T>(string tableId, IEnumerable<T>, RecordMapper<T>, UpsertOptions?)` | `Task<UpsertResult>` |
| `DeleteAsync(string tableId, string where)` | `Task<int>`, records deleted. Throws `ArgumentException` on an empty where |

## ReportsClient

| Method | Returns |
|---|---|
| `RunAsync(string tableId, string reportId, int? skip = null, int? top = null)` | `Task<RecordPage<Record>>` |
| `RunAllAsync(string tableId, string reportId, int? pageSize = null)` | `IAsyncEnumerable<Record>` |

## Metadata

| Method | Returns |
|---|---|
| `Apps.GetAsync(string appId)` | `Task<App>`: `Id`, `Name`, `Description`, `TimeZone`, `DateFormat`, `Created`, `Updated` |
| `Tables.ListAsync(string appId)` | `Task<IReadOnlyList<Table>>` |
| `Tables.GetAsync(string appId, string tableId)` | `Task<Table>`: `Id`, `Name`, `Alias`, `KeyFieldId`, `NextRecordId`, `SingleRecordName`, `PluralRecordName` and more |
| `Fields.ListAsync(string tableId)` | `Task<IReadOnlyList<Field>>`: `Id`, `Label`, `FieldType`, `Mode`, `Required`, `Unique`, `IsReadOnly`, `Properties` |

`App`, `Table` and `Field` keep unknown JSON properties in `ExtensionData`.

## RecordQuery

| Property | Type |
|---|---|
| `From` | `string`, table ID. Required |
| `Select` | `IReadOnlyList<int>?`, fids. Null means the table's default columns. The generic overloads fill it from the mapper |
| `Where` | `string?`. Assign a `Filter` |
| `SortBy` | `IReadOnlyList<Sort>?`. `Sort.Asc(fid)`, `Sort.Desc(fid)` |
| `GroupBy` | `IReadOnlyList<GroupBy>?` |
| `Options` | `QueryOptions?`: `Skip`, `Top`, `CompareWithAppLocalTime` |

## RecordPage<T>

`Records`, `Fields` (`ResultField`: `Id`, `Label`, `Type`), `TotalRecords`, `Skip`, `HasMore`.

## Record

Read-only `IReadOnlyDictionary<int, JsonElement>` with the `{"value": ...}` wrapper removed.

`Rid`, `GetString`, `GetDecimal`, `GetInt64`, `GetBoolean`, `GetDate` (returns `DateTime?`), `GetDateTime` (returns `DateTimeOffset?`), `Get<T>(fid)` and `Get<T>(fid, JsonTypeInfo<T>)` for AOT.

## RecordData and FieldValue

`RecordData` is a mutable fid to `FieldValue` map: `new RecordData { [6] = "Name", [9] = 12.5m }`.

`FieldValue` converts implicitly from `string`, `int`, `long`, `decimal`, `double`, `bool`, `DateTime`, `DateTimeOffset`, `DateOnly`, `string[]` (multi-select) and `JsonElement`. `FieldValue.From(object?)` converts a boxed value. `FieldValue.Null` clears a field when `WriteNulls` is set.

## UpsertOptions and UpsertResult

`UpsertOptions`: `MergeFieldId`, `FieldsToReturn`, `BatchSize` (1,000), `WriteNulls` (false).

`UpsertResult`: `CreatedRecordIds`, `UpdatedRecordIds`, `UnchangedRecordIds`, `TotalProcessed`, `LineErrors` (row index in your input to messages), `HasErrors`, `Records` (the fields from `FieldsToReturn`).

## Mapping

- `[Fid(int id)]` on a property, with `ReadOnly = true` for fields that must never be written.
- The class must be `partial` with a public parameterless constructor for the generator.
- `IRecordMapped<T>` is implemented by generated classes. `RecordMapper<T>` is the base type.
- `RecordMapper.Reflection<T>()` is the fallback. It is `[RequiresUnreferencedCode]`.
- Analyzer warnings QBN001 to QBN004 say why a type got no generated mapper.

## QuickbaseException

`StatusCode`, `QuickbaseMessage`, `Description`, `ResponseBody`, `RequestId` (the `QB-API-RAY` header).

## Telemetry

`QuickbaseTelemetry.ActivitySourceName` and `QuickbaseTelemetry.MeterName` are both `"QuickbaseNet"`. Instruments: `quickbase.client.request.duration`, `quickbase.client.retries`, `quickbase.client.records.returned`.

## Dependency injection (QuickbaseDotNet.Extensions.DependencyInjection)

Namespace `Microsoft.Extensions.DependencyInjection`.

| Method | Notes |
|---|---|
| `AddQuickbase(IConfiguration)` | Binds and validates `QuickbaseOptions`, registers `QuickbaseClient` |
| `AddQuickbase(Action<QuickbaseOptions>)` | |
| `AddQuickbase(string name, IConfiguration)` | Named client, resolved as a keyed service or through `QuickbaseClientFactory.Create(name)` |
| `AddQuickbase(string name, Action<QuickbaseOptions>)` | |
| `RemoveRetryHandler(this IHttpClientBuilder)` | Use before adding another resilience handler |

All `AddQuickbase` overloads return the `IHttpClientBuilder`.

## AI tools (QuickbaseDotNet.AI)

Namespace `QuickbaseNet.AI`.

`QuickbaseClient.AsAITools(QuickbaseToolOptions)` returns `IList<AITool>` for `ChatOptions.Tools`.

| Option | Default | Notes |
|---|---|---|
| `Apps` | required | App IDs the tools may use |
| `AllowWrites` | false | Adds upsert and delete tools |
| `RequireApprovalForWrites` | true | Wraps write tools in `ApprovalRequiredAIFunction` |
| `MaxRecords` | 100 | Cap per call, read or write |
| `MaxTextLength` | 1,000 | Longer text values are cut |
| `NamePrefix` | `quickbase_` | Prefix for every tool name |

Tools: `get_app`, `list_tables`, `describe_table`, `query_records`, `run_report`. With writes on, also `upsert_records` and `delete_records`. Each name starts with the prefix.
