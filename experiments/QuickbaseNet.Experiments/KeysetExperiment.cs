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

    public sealed record FilterProbe(string Timestamp, int OnOrAfter, int After, int Equal);

    private const int DateModified = 2;
    private const int RecordId = 3;

    public static async Task RunAsync(int trials, int pageSize, double editsPerSecond, CancellationToken ct)
    {
        var table = Env.Load<TestSetup>("setup").Sync;
        var qb = Clients.Library();

        // The keyset filter relies on OAF and AF comparing Date Modified to the millisecond.
        // Probe that first, so the result says whether the premise holds in this realm.
        var probe = await ProbeAsync(qb, table, ct);
        Console.WriteLine($"Filter probe at {probe.Timestamp}: OAF {probe.OnOrAfter}, AF {probe.After}, equal {probe.Equal}");
        if (probe.Equal == 0 && probe.After == probe.OnOrAfter && probe.After == table.Records)
        {
            Env.Save("keyset", new { Probe = probe, PageSize = pageSize, EditsPerSecond = editsPerSecond, Runs = Array.Empty<Run>() });
            Console.WriteLine("OAF and AF both match every record at the probe timestamp, so a keyset cursor on Date Modified cannot advance. Stopping before the trials.");
            return;
        }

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

        Env.Save("keyset", new { Probe = probe, PageSize = pageSize, EditsPerSecond = editsPerSecond, Runs = runs });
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

    // The fixed sample: ask for records after the last (Date Modified, Record ID#) received.
    private static async Task<(HashSet<long> Seen, DateTimeOffset Watermark, int Requests)> KeysetSyncAsync(QuickbaseClient qb, TestTable table, int pageSize, CancellationToken ct)
    {
        var cursorModified = DateTimeOffset.UnixEpoch;
        var cursorRid = 0L;
        var seen = new HashSet<long>();
        var requests = 0;

        while (true)
        {
            var page = await qb.Records.QueryAsync(new RecordQuery
            {
                From = table.TableId,
                Select = [RecordId, DateModified],
                Where = Filter.Fid(DateModified).OnOrAfter(cursorModified)
                    .And(Filter.Any(Filter.Fid(DateModified).After(cursorModified), Filter.Fid(RecordId).Over(cursorRid))),
                SortBy = [Sort.Asc(DateModified), Sort.Asc(RecordId)],
                Options = new QueryOptions { Top = pageSize },
            }, ct);
            requests++;
            if (page.Records.Count == 0)
            {
                break;
            }

            var added = 0;
            foreach (var record in page.Records)
            {
                added += seen.Add(record.Rid!.Value) ? 1 : 0;
            }

            // If the realm ignores the time of day in the filter, the cursor never moves past the
            // first page. Stop instead of spending the call budget on the same rows.
            if (added == 0)
            {
                throw new InvalidOperationException(
                    $"Keyset cursor did not advance at ({cursorModified:O}, {cursorRid}). Check the filter probe: OAF and AF must differ at the cursor.");
            }

            var last = page.Records[^1];
            cursorModified = last.GetDateTime(DateModified)!.Value;
            cursorRid = last.Rid!.Value;
        }

        return (seen, cursorModified, requests);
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

    private static async Task<FilterProbe> ProbeAsync(QuickbaseClient qb, TestTable table, CancellationToken ct)
    {
        var sample = await qb.Records.QueryAsync(new RecordQuery
        {
            From = table.TableId,
            Select = [RecordId, DateModified],
            SortBy = [Sort.Desc(DateModified)],
            Options = new QueryOptions { Top = 1, Skip = table.Records / 2 },
        }, ct);
        var ts = sample.Records[0].GetDateTime(DateModified)!.Value;

        async Task<int> CountAsync(Filter where) => (await qb.Records.QueryAsync(new RecordQuery
        {
            From = table.TableId,
            Select = [RecordId],
            Where = where,
            Options = new QueryOptions { Top = 1 },
        }, ct)).TotalRecords;

        var oaf = await CountAsync(Filter.Fid(DateModified).OnOrAfter(ts));
        var af = await CountAsync(Filter.Fid(DateModified).After(ts));
        return new FilterProbe(ts.ToString("O"), oaf, af, oaf - af);
    }
}
