using System.Text.Json.Nodes;

namespace QuickbaseNet.Experiments;

/// <summary>
/// Creates two small apps with deterministic synthetic data, sized for the free Builder plan
/// (1 MB of data per app, 1,000 API calls a month). Nothing here comes from real data.
/// <list type="bullet">
/// <item>Sync: 2,000 short rows, edited during the keyset experiment and used for the upsert experiment.</item>
/// <item>Wide: 220 rows of 20 text fields with 180 characters each, close to the per-app limit, for the paging experiment.</item>
/// </list>
/// </summary>
internal static class Setup
{
    public static async Task RunAsync(CancellationToken ct)
    {
        using var raw = new RawApi();
        var qb = Clients.Library();

        var sync = await CreateAsync(raw, "QuickbaseNet experiments: sync", "Sync", textFields: 1, textLength: 20, ct);
        sync = sync with { Records = 2000 };
        await SeedAsync(qb, sync, batch: 1000, ct);

        var wide = await CreateAsync(raw, "QuickbaseNet experiments: wide", "Wide", textFields: 20, textLength: 180, ct);
        wide = wide with { Records = 220 };
        await SeedAsync(qb, wide, batch: 110, ct);

        Env.Save("setup", new TestSetup(sync, wide));
        Console.WriteLine($"Setup used {CallCounter.Calls} API calls.");
    }

    private static async Task<TestTable> CreateAsync(RawApi raw, string appName, string tableName, int textFields, int textLength, CancellationToken ct)
    {
        // assignToken gives the user token running this access to the new app.
        var app = await raw.PostAsync("apps", new JsonObject
        {
            ["name"] = appName,
            ["description"] = "Synthetic data for reproducible QuickbaseNet experiments",
            ["assignToken"] = true,
        }, ct);
        var appId = app["id"]!.GetValue<string>();

        var table = await raw.PostAsync($"tables?appId={appId}", new JsonObject
        {
            ["name"] = tableName,
            ["singleRecordName"] = "Row",
            ["pluralRecordName"] = "Rows",
        }, ct);
        var tableId = table["id"]!.GetValue<string>();

        var textFids = new List<int>();
        for (var i = 1; i <= textFields; i++)
        {
            var field = await raw.PostAsync($"fields?tableId={tableId}", new JsonObject { ["label"] = $"T{i:00}", ["fieldType"] = "text" }, ct);
            textFids.Add(field["id"]!.GetValue<int>());
        }

        var numeric = await raw.PostAsync($"fields?tableId={tableId}", new JsonObject { ["label"] = "Amount", ["fieldType"] = "numeric" }, ct);
        Console.WriteLine($"Created app {appId} with table {tableName} ({tableId}) and {textFields} text fields");
        return new TestTable(tableName, appId, tableId, textFids, numeric["id"]!.GetValue<int>(), 0, textLength);
    }

    private static async Task SeedAsync(QuickbaseClient qb, TestTable table, int batch, CancellationToken ct)
    {
        // Same seed every time, so anyone rerunning setup gets identical data.
        var random = new Random(table.TextFids.Count);
        var rows = new List<RecordData>(table.Records);
        for (var r = 0; r < table.Records; r++)
        {
            var data = new RecordData { [table.NumericFid] = random.Next(1, 100_000) };
            foreach (var fid in table.TextFids)
            {
                data[fid] = Text(random, table.TextLength);
            }

            rows.Add(data);
        }

        var result = await qb.Records.UpsertAsync(table.TableId, rows, new UpsertOptions { BatchSize = batch }, ct);
        if (result.HasErrors)
        {
            throw new InvalidOperationException($"Seeding {table.Name} hit {result.LineErrors.Count} line errors.");
        }

        Console.WriteLine($"  {table.Name}: {table.Records:N0} rows");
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
