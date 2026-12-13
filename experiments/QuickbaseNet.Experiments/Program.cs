using QuickbaseNet.Experiments;

// Reproducible experiments behind the article "Moving Low-Code Data Without Losing Records".
// Every command works on synthetic data in a test realm. See experiments/README.md.
using var cancel = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel.Cancel(); };
var ct = cancel.Token;

int Arg(string name, int fallback) =>
    Array.IndexOf(args, name) is var i and >= 0 && i + 1 < args.Length ? int.Parse(args[i + 1]) : fallback;

double ArgD(string name, double fallback) =>
    Array.IndexOf(args, name) is var i and >= 0 && i + 1 < args.Length ? double.Parse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture) : fallback;

switch (args.FirstOrDefault())
{
    case "setup":
        await Setup.RunAsync(Arg("--narrow", 50_000), Arg("--medium", 20_000), Arg("--wide", 5_000), ct);
        break;
    case "paging":
        await PagingExperiment.RunAsync([1000, 250], ct);
        break;
    case "retry":
        await RetryExperiment.RunAsync(Arg("--requests", 60), ct);
        break;
    case "upsert":
        await UpsertExperiment.RunAsync(ct);
        break;
    case "keyset":
        await KeysetExperiment.RunAsync(Arg("--trials", 3), Arg("--page", 500), ArgD("--edits", 2), ct);
        break;
    default:
        Console.WriteLine("Commands: setup | paging | retry | upsert | keyset");
        return 1;
}

return 0;
