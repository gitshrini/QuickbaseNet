using System.Text.Json.Nodes;

namespace QuickbaseNet.Experiments;

/// <summary>
/// Lesson 1. Reads each table in full twice: once with the common hand-written loop that adds
/// <c>top</c> to <c>skip</c>, once with QuickbaseNet's pager that advances by records received.
/// </summary>
internal static class PagingExperiment
{
    public sealed record PageSize(int Skip, int Returned);

    public sealed record Run(string Table, int Fields, int Top, int TotalRecords, int NaiveDistinct, int NaiveLost, List<PageSize> NaivePages, int LibraryDistinct, int LibraryLost);

    public static async Task RunAsync(int[] tops, CancellationToken ct)
    {
        var app = Env.Load<TestApp>("setup");
        using var raw = new RawApi();
        var qb = Clients.Library();
        var runs = new List<Run>();

        foreach (var table in app.Tables)
        {
            var select = new List<int> { 3 };
            select.AddRange(table.TextFids);
            select.Add(table.NumericFid);

            foreach (var top in tops)
            {
                // The naive loop: skip += top, stop when skip reaches the reported total.
                var seen = new HashSet<long>();
                var pages = new List<PageSize>();
                var total = 0;
                var skip = 0;
                do
                {
                    var body = new JsonObject
                    {
                        ["from"] = table.TableId,
                        ["select"] = new JsonArray(select.Select(f => (JsonNode)f).ToArray()),
                        ["sortBy"] = new JsonArray(new JsonObject { ["fieldId"] = 3, ["order"] = "ASC" }),
                        ["options"] = new JsonObject { ["skip"] = skip, ["top"] = top },
                    };
                    var page = await raw.PostAsync("records/query", body, ct);
                    total = page["metadata"]!["totalRecords"]!.GetValue<int>();
                    var data = page["data"]!.AsArray();
                    pages.Add(new PageSize(skip, data.Count));
                    foreach (var row in data)
                    {
                        seen.Add(row!["3"]!["value"]!.GetValue<long>());
                    }

                    skip += top;
                }
                while (skip < total);

                // QuickbaseNet: advance by what arrived.
                var libSeen = new HashSet<long>();
                await foreach (var record in qb.Records.QueryAllAsync(new RecordQuery
                {
                    From = table.TableId,
                    Select = select,
                    SortBy = [Sort.Asc(3)],
                    Options = new QueryOptions { Top = top },
                }, ct))
                {
                    libSeen.Add(record.Rid!.Value);
                }

                var run = new Run(table.Name, table.FieldCount, top, total, seen.Count, total - seen.Count, pages, libSeen.Count, total - libSeen.Count);
                runs.Add(run);
                Console.WriteLine($"{table.Name,-7} top={top,5}: total {total:N0}, naive read {seen.Count:N0} (lost {run.NaiveLost:N0}), QuickbaseNet read {libSeen.Count:N0} (lost {run.LibraryLost:N0}), smallest page {pages.Min(p => p.Returned)}");
            }
        }

        Env.Save("paging", runs);
    }
}
