using System.Diagnostics;

namespace QuickbaseNet.Experiments;

/// <summary>
/// Lesson 4. Syncs the Sync table from scratch while a second task edits random records,
/// once with offset paging sorted by Date Modified (the original sample) and once with keyset
/// paging (the fixed sample). Afterwards a quiet full read shows which records each sync missed
/// and which of those the next run would never ask for again.
/// </summary>
internal static class KeysetExperiment
{
    public sealed record Run(string Paging, int Trial, int TotalRecords, int Read, int Edits, int Missed, int LostForGood, int Requests, double Seconds);

    private const int DateModified = 2;
    private const int RecordId = 3;

    public static async Task RunAsync(int trials, int pageSize, double editsPerSecond, CancellationToken ct)
    {
        var table = Env.Load<TestSetup>("setup").Sync;
        var qb = Clients.Library();

        var runs = new List<Run>();
        for (var trial = 1; trial <= trials; trial++)
        {
            foreach (var paging in new[] { "offset", "keyset" })
            {
                using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
                var editor = EditAsync(qb, table, editsPerSecond, trial * 100 + (paging == "offset" ? 1 : 2), stop.Token);

                var watch = Stopwatch.StartNew();
                var (seen, watermark, requests) = paging == "offset"
                    ? await OffsetSyncAsync(qb, table, pageSize, ct)
                    : await KeysetSyncAsync(qb, table, pageSize, ct);
                watch.Stop();

                await stop.CancelAsync();
                var edits = await editor;

                // Quiet full read: what exists now, and when each record last changed.
                var all = new Dictionary<long, DateTimeOffset>();
                await foreach (var record in qb.Records.QueryAllAsync(new RecordQuery
                {
                    From = table.TableId,
                    Select = [RecordId, DateModified],
                    Options = new QueryOptions { Top = 5000 },
                }, ct))
                {
                    all[record.Rid!.Value] = record.GetDateTime(DateModified)!.Value;
                }

                var missed = all.Keys.Where(rid => !seen.Contains(rid)).ToList();

                // The next run asks for Date Modified on or after the watermark, so a missed record
                // modified before it is never read again.
                var lost = missed.Count(rid => all[rid] < watermark);

                var run = new Run(paging, trial, all.Count, seen.Count, edits, missed.Count, lost, requests, Math.Round(watch.Elapsed.TotalSeconds, 1));
                runs.Add(run);
                Console.WriteLine($"trial {trial} {paging,-6}: read {seen.Count:N0} of {all.Count:N0} with {edits} edits, missed {missed.Count}, lost for good {lost}, {requests} requests, {run.Seconds}s");
            }
        }

        Env.Save("keyset", new { PageSize = pageSize, EditsPerSecond = editsPerSecond, Runs = runs });
        Console.WriteLine($"Used {CallCounter.Calls} Quickbase API calls.");
    }

    // The original sample: offset paging over Date Modified, via QueryAllAsync.
    private static async Task<(HashSet<long> Seen, DateTimeOffset Watermark, int Requests)> OffsetSyncAsync(QuickbaseClient qb, TestTable table, int pageSize, CancellationToken ct)
    {
        var since = DateTimeOffset.UnixEpoch;
        var watermark = since;
        var seen = new HashSet<long>();
        var count = 0;
        await foreach (var record in qb.Records.QueryAllAsync(new RecordQuery
        {
            From = table.TableId,
            Select = [RecordId, DateModified],
            Where = Filter.Fid(DateModified).OnOrAfter(since),
            SortBy = [Sort.Asc(DateModified), Sort.Asc(RecordId)],
            Options = new QueryOptions { Top = pageSize },
        }, ct))
        {
            seen.Add(record.Rid!.Value);
            var modified = record.GetDateTime(DateModified)!.Value;
            watermark = modified > watermark ? modified : watermark;
            count++;
        }

        return (seen, watermark, (count + pageSize - 1) / pageSize);
    }

    // The fixed sample. Quickbase stores Date Modified to the millisecond but returns it rounded down
    // to the second (see results/datetime-probe.json), so the cursor reads one whole second at a time,
    // keyed on Record ID# inside it, then jumps to the next second that holds any change.
    private static async Task<(HashSet<long> Seen, DateTimeOffset Watermark, int Requests)> KeysetSyncAsync(QuickbaseClient qb, TestTable table, int pageSize, CancellationToken ct)
    {
        var second = DateTimeOffset.UnixEpoch;
        var cursorRid = 0L;
        var inSecond = true;
        var seen = new HashSet<long>();
        var requests = 0;

        while (true)
        {
            var page = await qb.Records.QueryAsync(new RecordQuery
            {
                From = table.TableId,
                Select = [RecordId, DateModified],
                Where = inSecond
                    ? Filter.All(
                        Filter.Fid(DateModified).OnOrAfter(second),
                        Filter.Fid(DateModified).Before(second.AddSeconds(1)),
                        Filter.Fid(RecordId).Over(cursorRid))
                    : Filter.Fid(DateModified).OnOrAfter(second.AddSeconds(1)),
                SortBy = inSecond ? [Sort.Asc(RecordId)] : [Sort.Asc(DateModified), Sort.Asc(RecordId)],
                Options = new QueryOptions { Top = pageSize },
            }, ct);
            requests++;
            if (page.Records.Count == 0)
            {
                if (!inSecond)
                {
                    break;
                }

                inSecond = false;
                continue;
            }

            foreach (var record in page.Records)
            {
                seen.Add(record.Rid!.Value);
            }

            var last = page.Records[^1];
            if (inSecond)
            {
                cursorRid = last.Rid!.Value;
            }
            else
            {
                second = last.GetDateTime(DateModified)!.Value;
                second = new DateTimeOffset(second.UtcTicks - (second.UtcTicks % TimeSpan.TicksPerSecond), TimeSpan.Zero);
                cursorRid = 0;
                inSecond = true;
            }
        }

        return (seen, second, requests);
    }

    // Edits random records at a steady rate until cancelled, like users working during a sync.
    private static async Task<int> EditAsync(QuickbaseClient qb, TestTable table, double perSecond, int seed, CancellationToken ct)
    {
        var random = new Random(seed);
        var interval = TimeSpan.FromSeconds(1 / perSecond);
        var edits = 0;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var rid = random.Next(1, table.Records + 1);
                await qb.Records.UpsertAsync(table.TableId, [new RecordData { [RecordId] = rid, [table.TextFids[0]] = Setup.Text(random, 40) }], new UpsertOptions { MergeFieldId = RecordId }, ct);
                edits++;
                await Task.Delay(interval, ct);
            }
        }
        catch (OperationCanceledException)
        {
        }

        return edits;
    }
}
