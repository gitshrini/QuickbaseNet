using QuickbaseNet.Experiments;

// Reproducible experiments behind the article "Moving Low-Code Data Without Losing Records".
// Every command works on synthetic data. See experiments/README.md.
using var cancel = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel.Cancel(); };
var ct = cancel.Token;

int Arg(string name, int fallback) =>
    Array.IndexOf(args, name) is var i and >= 0 && i + 1 < args.Length ? int.Parse(args[i + 1]) : fallback;

double ArgD(string name, double fallback) =>
    Array.IndexOf(args, name) is var i and >= 0 && i + 1 < args.Length ? double.Parse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture) : fallback;

bool Flag(string name) => args.Contains(name);

// Per-command caps on real API calls, sized for the free plan's 1,000 calls a month.
switch (args.FirstOrDefault())
{
    case "setup":
        CallCounter.Budget = Arg("--budget", 60);
        await Setup.RunAsync(ct);
        break;
    case "paging":
        CallCounter.Budget = Arg("--budget", 20);
        await PagingExperiment.RunAsync(Flag("--real"), Flag("--simulated"), ct);
        break;
    case "retry":
        await RetryExperiment.RunAsync(Arg("--requests", 40), ct);
        break;
    case "upsert":
        CallCounter.Budget = Arg("--budget", 20);
        await UpsertExperiment.RunAsync(ct);
        break;
    case "keyset":
        CallCounter.Budget = Arg("--budget", 250);
        await KeysetExperiment.RunAsync(Arg("--trials", 3), Arg("--page", 100), ArgD("--edits", 1), ct);
        break;
    default:
        Console.WriteLine("Commands: setup | paging [--real|--simulated] | retry | upsert | keyset");
        return 1;
}

return 0;
