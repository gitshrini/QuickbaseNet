# Incremental sync

The common job is to copy records that changed since the last run into another store, such as Azure SQL.

```csharp
var since = await store.GetWatermarkAsync(cancellationToken);   // DateTimeOffset, start at DateTimeOffset.UnixEpoch
var cursorModified = since;
var cursorRid = 0L;

while (true)
{
    var page = await qb.Records.QueryAsync<Project>(new RecordQuery
    {
        From = tableId,
        // Records after (cursorModified, cursorRid) in Date Modified, Record ID# order.
        Where = Filter.Fid(2).OnOrAfter(cursorModified)
            .And(Filter.Any(Filter.Fid(2).After(cursorModified), Filter.Fid(3).Over(cursorRid))),
        SortBy = [Sort.Asc(2), Sort.Asc(3)],
        Options = new QueryOptions { Top = 500 },
    }, cancellationToken);

    if (page.Records.Count == 0)
    {
        break;   // only an empty page means the end; a short page does not
    }

    var last = page.Records[^1];
    cursorModified = last.Modified;
    cursorRid = last.Rid;

    // Keyed on Record ID#, so repeats are harmless. Rows and watermark in one transaction.
    await store.SaveAsync(page.Records, watermark: cursorModified, cancellationToken);
}
```

Map fid 2 on the class as `[Fid(2, ReadOnly = true)] public DateTimeOffset Modified { get; set; }` and fid 3 as `[Fid(3)] public long Rid { get; set; }`.

## Why it is written this way

- **Page by key, not with `QueryAllAsync`.** `QueryAllAsync` pages by offset, which is right for a full read but wrong when the sort key is Date Modified. An edit made while the job reads moves an already-read record to the end and shifts the rest back one place, so the next offset skips a record. The watermark then moves past it and no later run reads it. Asking for records after the last one received cannot skip anything.
- **`OnOrAfter` for the first page.** The first query starts at the stored watermark with Record ID# 0, so records that share the watermark's millisecond are read again rather than lost. The merge makes the repeat harmless. The filter only compares timestamps with `OAF` and `AF`, never with an exact match.
- **A short page is not the end.** Quickbase caps each response by payload size, so a page can hold fewer than `Top` records while more remain. Stop only on an empty page.
- **Merge, do not insert.** Every run overlaps the last one by at least one record, so the target must upsert on Record ID#.
- **Save the watermark with the data it covers, never before.** The sample writes each page and its watermark in one transaction. If a run fails part way, the next run starts from the last saved watermark and redoes only the unsaved work.

## Deletes

Quickbase does not report deleted records through the API. To mirror deletes, periodically read all Record ID#s (`Select = [3]`) and remove target rows whose ID is missing.

## Sample

`samples/FunctionsSync` in the repository is a complete Azure Functions timer job that does this with a managed identity, Key Vault and Azure SQL.
