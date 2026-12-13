using System.Text.Json.Nodes;

namespace QuickbaseNet.Experiments;

/// <summary>
/// Creates the test app: three tables of 10, 50 and 200 text fields plus one numeric field each,
/// filled with deterministic synthetic text. Nothing here comes from real data.
/// </summary>
internal static class Setup
{
    public static async Task RunAsync(int narrowRows, int mediumRows, int wideRows, CancellationToken ct)
    {
        using var raw = new RawApi();
        var qb = Clients.Library();

        var app = await raw.PostAsync("apps", new JsonObject
        {
            ["name"] = "QuickbaseNet experiments",
            ["description"] = "Synthetic data for reproducible QuickbaseNet experiments",
            ["assignToken"] = true,
        }, ct);
        var appId = app["id"]!.GetValue<string>();
        Console.WriteLine($"Created app {appId}");

        var tables = new List<TestTable>();
        foreach (var (name, fields, rows) in new[] { ("Narrow", 10, narrowRows), ("Medium", 50, mediumRows), ("Wide", 200, wideRows) })
        {
            var table = await raw.PostAsync($"tables?appId={appId}", new JsonObject
            {
                ["name"] = name,
                ["singleRecordName"] = "Row",
                ["pluralRecordName"] = "Rows",
            }, ct);
            var tableId = table["id"]!.GetValue<string>();

            var textFids = new List<int>();
            for (var i = 1; i <= fields; i++)
            {
                var field = await raw.PostAsync($"fields?tableId={tableId}", new JsonObject { ["label"] = $"T{i:000}", ["fieldType"] = "text" }, ct);
                textFids.Add(field["id"]!.GetValue<int>());
            }

            var numeric = await raw.PostAsync($"fields?tableId={tableId}", new JsonObject { ["label"] = "Amount", ["fieldType"] = "numeric" }, ct);
            var numericFid = numeric["id"]!.GetValue<int>();
            Console.WriteLine($"Created {name} ({tableId}) with {fields} text fields");

            var info = new TestTable(name, tableId, fields, textFids, numericFid, rows);
            await SeedAsync(qb, info, ct);
            tables.Add(info);
        }

        Env.Save("setup", new TestApp(appId, tables));
    }

    private static async Task SeedAsync(QuickbaseClient qb, TestTable table, CancellationToken ct)
    {
        // Same seed every time, so anyone rerunning setup gets byte-identical data.
        var random = new Random(table.FieldCount);
        var batch = table.FieldCount >= 200 ? 200 : 1000;
        var written = 0;

        while (written < table.Records)
        {
            var count = Math.Min(batch * 5, table.Records - written);
            var rows = new List<RecordData>(count);
            for (var r = 0; r < count; r++)
            {
                var data = new RecordData { [table.NumericFid] = random.Next(1, 100_000) };
                foreach (var fid in table.TextFids)
                {
                    data[fid] = Text(random, 40);
                }

                rows.Add(data);
            }

            var result = await qb.Records.UpsertAsync(table.TableId, rows, new UpsertOptions { BatchSize = batch }, ct);
            if (result.HasErrors)
            {
                throw new InvalidOperationException($"Seeding {table.Name} hit {result.LineErrors.Count} line errors.");
            }

            written += count;
            Console.WriteLine($"  {table.Name}: {written:N0} of {table.Records:N0}");
        }
    }

    internal static string Text(Random random, int length)
    {
        const string alphabet = "abcdefghijklmnopqrstuvwxyz0123456789 ";
        return string.Create(length, random, static (span, rng) =>
        {
            for (var i = 0; i < span.Length; i++)
            {
                span[i] = alphabet[rng.Next(alphabet.Length)];
            }
        });
    }
}
