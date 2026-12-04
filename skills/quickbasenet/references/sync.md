# Incremental sync

The common job is to copy records that changed since the last run into another store, such as Azure SQL.

```csharp
var watermark = await store.GetWatermarkAsync(cancellationToken);   // DateTimeOffset, start at DateTimeOffset.MinValue
var newest = watermark;

var query = new RecordQuery
{
    From = tableId,
    Where = Filter.Fid(2).OnOrAfter(watermark),
    SortBy = [Sort.Asc(2)],
};

await foreach (var project in qb.Records.QueryAllAsync<Project>(query, cancellationToken))
{
    await store.MergeAsync(project, cancellationToken);   // keyed on Record ID#, so repeats are harmless
    if (project.Modified > newest)
    {
        newest = project.Modified;
    }
}

await store.SetWatermarkAsync(newest, cancellationToken);
```

Map fid 2 on the class as `[Fid(2, ReadOnly = true)] public DateTimeOffset Modified { get; set; }`.

## Why it is written this way

- **`OnOrAfter`, not `After`.** Two edits in the same millisecond as the watermark would be lost with `After`. `OnOrAfter` reads the boundary record again. The merge makes that harmless.
- **The watermark is the newest Date Modified read, not the job's clock.** Clocks drift. A record edited while the job pages moves to the end of the sort order. Using the newest value actually read means it is picked up next run instead of skipped.
- **Merge, do not insert.** Every run overlaps the last one by at least one record, so the target must upsert on Record ID#.
- **Save the watermark with the data it covers, never before.** The sample writes each batch and its watermark in one transaction. If a run fails part way, the next run starts from the last saved watermark and redoes only the unsaved work.

## Deletes

Quickbase does not report deleted records through the API. To mirror deletes, periodically read all Record ID#s (`Select = [3]`) and remove target rows whose ID is missing.

## Sample

`samples/FunctionsSync` in the repository is a complete Azure Functions timer job that does this with a managed identity, Key Vault and Azure SQL.
