# Incremental sync

The common job is to copy records that changed since the last run into another store, such as Azure SQL.

```csharp
var since = await store.GetWatermarkAsync(cancellationToken);   // DateTimeOffset, start at DateTimeOffset.UnixEpoch
var second = new DateTimeOffset(since.UtcTicks - since.UtcTicks % TimeSpan.TicksPerSecond, TimeSpan.Zero);
var cursorRid = 0L;
var inSecond = true;

while (true)
{
    var page = await qb.Records.QueryAsync<Project>(new RecordQuery
    {
        From = tableId,
        // Either the rest of one Date Modified second, by Record ID#, or everything after that second.
        Where = inSecond
            ? Filter.All(Filter.Fid(2).OnOrAfter(second), Filter.Fid(2).Before(second.AddSeconds(1)), Filter.Fid(3).Over(cursorRid))
            : Filter.Fid(2).OnOrAfter(second.AddSeconds(1)),
        SortBy = inSecond ? [Sort.Asc(3)] : [Sort.Asc(2), Sort.Asc(3)],
        Options = new QueryOptions { Top = 500 },
    }, cancellationToken);

    if (page.Records.Count == 0)
    {
        if (!inSecond) break;   // only an empty page means the end; a short page does not
        inSecond = false;
        continue;
    }

    var last = page.Records[^1];
    if (inSecond)
    {
        cursorRid = last.Rid;
    }
    else
    {
        // Earlier seconds in this page are complete. The last one may be cut off: read it again whole.
        second = new DateTimeOffset(last.Modified.UtcTicks - last.Modified.UtcTicks % TimeSpan.TicksPerSecond, TimeSpan.Zero);
        cursorRid = 0;
        inSecond = true;
    }

    // Keyed on Record ID#, so repeats are harmless. Rows and watermark in one transaction.
    await store.SaveAsync(page.Records, watermark: second, cancellationToken);
}
```

Map fid 2 on the class as `[Fid(2, ReadOnly = true)] public DateTimeOffset Modified { get; set; }` and fid 3 as `[Fid(3)] public long Rid { get; set; }`.

## Why it is written this way

- **Page by key, not with `QueryAllAsync`.** `QueryAllAsync` pages by offset, which is right for a full read but wrong when the sort key is Date Modified. An edit made while the job reads moves an already-read record to the end and shifts the rest back one place, so the next offset skips a record. The watermark then moves past it and no later run reads it. Asking for records after the last one received cannot skip anything.
- **Key on whole seconds.** Quickbase stores Date Modified to the millisecond and filters on that, but the API returns it rounded down to the second. A cursor of (Date Modified, Record ID#) taken from a returned row therefore sits before every row in its second, and a filter such as `AF` on it matches the whole second again. A second with more rows than one page then stops the loop from moving. Reading one second at a time by Record ID#, then jumping to the next second, avoids this.
- **The watermark is a whole second.** The next run starts by reading the watermark's second again, so records that share it are read twice rather than lost. The merge makes the repeat harmless.
- **A short page is not the end.** Quickbase caps each response by payload size, so a page can hold fewer than `Top` records while more remain. Stop only on an empty page.
- **Merge, do not insert.** Every run overlaps the last one, so the target must upsert on Record ID#.
- **Save the watermark with the data it covers, never before.** The sample writes each page and its watermark in one transaction. If a run fails part way, the next run starts from the last saved watermark and redoes only the unsaved work.

## Deletes

Quickbase does not report deleted records through the API. To mirror deletes, periodically read all Record ID#s (`Select = [3]`) and remove target rows whose ID is missing.

## Sample

`samples/FunctionsSync` in the repository is a complete Azure Functions timer job that does this with a managed identity, Key Vault and Azure SQL.
