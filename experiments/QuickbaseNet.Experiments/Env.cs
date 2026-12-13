using System.Text.Json;

namespace QuickbaseNet.Experiments;

/// <summary>Connection settings and the ids that setup created, shared by every experiment.</summary>
internal static class Env
{
    // The realm and token come from the environment so nothing secret is ever committed.
    // When the token is injected by an outbound proxy, any placeholder will do here.
    // Simulated runs never reach Quickbase, so a missing realm only fails once a real request is made.
    public static string Realm => Environment.GetEnvironmentVariable("QB_REALM") ?? "realm-not-set.quickbase.com";

    public static string Token => Environment.GetEnvironmentVariable("QB_USER_TOKEN") is { Length: > 0 } t ? t : "injected-by-proxy";

    public static string ResultsDir
    {
        get
        {
            var dir = Environment.GetEnvironmentVariable("QB_RESULTS") ?? Path.Combine(FindRepoRoot(), "experiments", "results");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static void Save<T>(string name, T value)
    {
        var path = Path.Combine(ResultsDir, name + ".json");
        File.WriteAllText(path, JsonSerializer.Serialize(value, Json));
        Console.WriteLine($"Wrote {path}");
    }

    public static T Load<T>(string name)
    {
        var path = Path.Combine(ResultsDir, name + ".json");
        if (!File.Exists(path))
        {
            throw new InvalidOperationException($"{path} is missing. Run the setup command first.");
        }

        return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json)!;
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "QuickbaseNet.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? Directory.GetCurrentDirectory();
    }
}

/// <summary>What setup created in the test realm. Each table lives in its own app because the free plan caps data per app.</summary>
internal sealed record TestSetup(TestTable Sync, TestTable Wide);

/// <summary>A synthetic table: its app and table ids, the fids of its text fields, its numeric fid and record count.</summary>
internal sealed record TestTable(string Name, string AppId, string TableId, List<int> TextFids, int NumericFid, int Records, int TextLength);
