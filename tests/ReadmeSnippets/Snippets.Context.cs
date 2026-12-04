global using System.Net;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Hosting;
global using OpenTelemetry.Metrics;
global using OpenTelemetry.Trace;
global using QuickbaseNet;

namespace ReadmeSnippets;

// Names the README uses without declaring them. Locals declared inside a snippet shadow these.
public static partial class Snippets
{
    private static readonly string token = "b1234_xyz";
    private static readonly string tableId = "bqx7xre7m";
    private static readonly QuickbaseClient qb = new(new QuickbaseOptions { Realm = "acme", UserToken = token });
    private static readonly HostApplicationBuilder builder = Host.CreateApplicationBuilder();
    private static readonly List<Project> projects = [];
    private static readonly Microsoft.Extensions.AI.IChatClient chatClient = null!;
}

public sealed class LegacyProject
{
    public string? Name { get; set; }
}

public sealed class VaultToken
{
    public ValueTask<QuickbaseToken> GetAsync(CancellationToken cancellationToken) => new(QuickbaseToken.User("from-vault"));
}
