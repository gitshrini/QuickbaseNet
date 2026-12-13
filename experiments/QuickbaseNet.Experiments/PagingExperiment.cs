using System.Text.Json.Nodes;

namespace QuickbaseNet.Experiments;

/// <summary>
/// Lesson 1. Reads a table in full with the common hand-written loop that adds <c>top</c> to
/// <c>skip</c>, and with QuickbaseNet's pager that advances by records received.
/// Part A runs against the real Wide table. Part B runs against <see cref="SimulatedQuickbase"/>
/// at sizes the free plan cannot hold, across table widths of 10, 50 and 200 fields.
/// </summary>
internal static class PagingExperiment
{
    public sealed record Run(string Source, int Fields, int Top, int TotalRecords, int NaiveRead, int NaiveLost, int LibraryRead, int LibraryLost, List<int> PageSizes);

    public static async Task RunAsync(bool realOnly, bool simulatedOnly, CancellationToken ct)
    {
        var runs = new List<Run>();

        if (!simulatedOnly)
        {
            var wide = Env.Load<TestSetup>("setup").Wide;
            var select = new List<int> { 3 };
            select.AddRange(wide.TextFids);
            using var raw = new RawApi();
            runs.Add(await CompareAsync("quickbase", wide.TableId, wide.TextFids.Count, select, 1000, raw, Clients.Library(), ct));
        }

        if (!realOnly)
        {
            // 10,000 records of 40-character text fields, with a 1 MB response budget.
            foreach (var fields in new[] { 10, 50, 200 })
            {
                var server = new SimulatedQuickbase(records: 10_000, fields, textLength: 40, byteBudget: 1_000_000);
                using var raw = new RawApi(server);
                var qb = new QuickbaseClient(new HttpClient(server), new QuickbaseOptions { Realm = "simulated", UserToken = "simulated" });
                var select = Enumerable.Range(10, fields).Prepend(3).ToList();
                runs.Add(await CompareAsync("simulated", "bsimulated", fields, select, 1000, raw, qb, ct));
            }
        }

        Env.Save(realOnly ? "paging-real" : simulatedOnly ? "paging-simulated" : "paging", runs);
        Console.WriteLine($"Used {CallCounter.Calls} Quickbase API calls.");
    }

    private static async Task<Run> CompareAsync(string source, string tableId, int fields, List<int> select, int top, RawApi raw, QuickbaseClient qb, CancellationToken ct)
    {
        // The naive loop: skip += top, stop when skip reaches the reported total.
        var seen = new HashSet<long>();
        var pageSizes = new List<int>();
        var total = 0;
        var skip = 0;
        do
        {
            var page = await raw.PostAsync("records/query", new JsonObject
            {
                ["from"] = tableId,
                ["select"] = new JsonArray(select.Select(f => (JsonNode)f).ToArray()),
                ["sortBy"] = new JsonArray(new JsonObject { ["fieldId"] = 3, ["order"] = "ASC" }),
                ["options"] = new JsonObject { ["skip"] = skip, ["top"] = top },
            }, ct);
            total = page["metadata"]!["totalRecords"]!.GetValue<int>();
            var data = page["data"]!.AsArray();
            pageSizes.Add(data.Count);
            foreach (var row in data)
            {
                seen.Add(row!["3"]!["value"]!.GetValue<long>());
            }

            skip += top;
        }
        while (skip < total);

        // QuickbaseNet: advance by what arrived.
        var library = new HashSet<long>();
        await foreach (var record in qb.Records.QueryAllAsync(new RecordQuery
        {
            From = tableId,
            Select = select,
            SortBy = [Sort.Asc(3)],
            Options = new QueryOptions { Top = top },
        }, ct))
        {
            library.Add(record.Rid!.Value);
        }

        var run = new Run(source, fields, top, total, seen.Count, total - seen.Count, library.Count, total - library.Count, pageSizes);
        Console.WriteLine($"{source,-9} {fields,3} fields: total {total:N0}, naive read {seen.Count:N0} (lost {run.NaiveLost:N0}), QuickbaseNet read {library.Count:N0} (lost {run.LibraryLost:N0}), naive page sizes {string.Join(",", pageSizes.Take(6))}{(pageSizes.Count > 6 ? ",..." : "")}");
        return run;
    }
}
