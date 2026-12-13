using System.Text.Json.Nodes;

namespace QuickbaseNet.Experiments;

/// <summary>
/// Lesson 3. Writes 1,000 rows with known bad rows in batches of 200, once by hand and once
/// with QuickbaseNet, and compares the row numbers each reports against the rows that were bad.
/// </summary>
internal static class UpsertExperiment
{
    public sealed record Result(int Rows, int BatchSize, List<int> BadRows, List<int> NaiveReported, int NaiveCorrect, List<int> LibraryReported, int LibraryCorrect, List<string> SampleMessages);

    public static async Task RunAsync(CancellationToken ct)
    {
        var table = Env.Load<TestSetup>("setup").Sync;
        using var raw = new RawApi();
        var qb = Clients.Library();

        const int Rows = 1000;
        const int Batch = 200;
        var random = new Random(3);

        // 1-based positions in the caller's list that carry text in a numeric field.
        var bad = Enumerable.Range(0, 10).Select(_ => random.Next(1, Rows + 1)).Distinct().Order().ToList();
        var badSet = bad.ToHashSet();

        JsonObject Row(int position) => new()
        {
            [table.TextFids[0].ToString()] = new JsonObject { ["value"] = "upsert-test " + position },
            [table.NumericFid.ToString()] = new JsonObject { ["value"] = badSet.Contains(position) ? "not a number" : position },
        };

        // By hand: send batches and merge lineErrors keys as Quickbase returns them.
        var naive = new List<int>();
        var messages = new List<string>();
        for (var start = 1; start <= Rows; start += Batch)
        {
            var data = new JsonArray(Enumerable.Range(start, Math.Min(Batch, Rows - start + 1)).Select(p => (JsonNode)Row(p)).ToArray());
            var response = await raw.PostAsync("records", new JsonObject { ["to"] = table.TableId, ["data"] = data }, ct);
            if (response["metadata"]?["lineErrors"] is JsonObject errors)
            {
                foreach (var (key, value) in errors)
                {
                    naive.Add(int.Parse(key));
                    if (messages.Count < 3)
                    {
                        messages.Add(value!.ToJsonString());
                    }
                }
            }
        }

        // QuickbaseNet: same rows, same batch size.
        var rows = Enumerable.Range(1, Rows).Select(p => new RecordData
        {
            [table.TextFids[0]] = "upsert-test " + p,
            [table.NumericFid] = badSet.Contains(p) ? "not a number" : p,
        }).ToList();
        var result = await qb.Records.UpsertAsync(table.TableId, rows, new UpsertOptions { BatchSize = Batch }, ct);
        var library = result.LineErrors.Keys.Order().ToList();

        naive.Sort();
        var outcome = new Result(Rows, Batch, bad, naive, naive.Count(badSet.Contains), library, library.Count(badSet.Contains), messages);
        Console.WriteLine($"Bad rows {bad.Count}. By hand: {naive.Count} reported, {outcome.NaiveCorrect} point at a bad row. QuickbaseNet: {library.Count} reported, {outcome.LibraryCorrect} point at a bad row.");

        // Leave the table as setup made it.
        await qb.Records.DeleteAsync(table.TableId, Filter.Fid(table.TextFids[0]).StartsWith("upsert-test "), ct);
        Env.Save("upsert", outcome);
        Console.WriteLine($"Used {CallCounter.Calls} Quickbase API calls.");
    }
}
