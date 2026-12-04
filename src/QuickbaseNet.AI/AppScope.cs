using System.Collections.Concurrent;

namespace QuickbaseNet.AI;

/// <summary>Enforces the app allowlist and caches each app's tables for the life of the tool set.</summary>
internal sealed class AppScope(QuickbaseClient client, IReadOnlyList<string> apps, string listTablesTool)
{
    private readonly ConcurrentDictionary<string, IReadOnlyList<Table>> _tables = new(StringComparer.Ordinal);

    public IReadOnlyList<string> Apps => apps;

    public string ResolveApp(string? appId)
    {
        if (appId is null)
        {
            return apps.Count == 1
                ? apps[0]
                : throw new ToolException($"app_id is required. Allowed apps: {string.Join(", ", apps)}.");
        }

        return apps.Contains(appId, StringComparer.Ordinal)
            ? appId
            : throw new ToolException($"App {appId} is not allowed. Allowed apps: {string.Join(", ", apps)}.");
    }

    public async Task<IReadOnlyList<Table>> TablesAsync(string appId, CancellationToken cancellationToken)
    {
        if (_tables.TryGetValue(appId, out var cached))
        {
            return cached;
        }

        var tables = await client.Tables.ListAsync(appId, cancellationToken).ConfigureAwait(false);
        _tables[appId] = tables;
        return tables;
    }

    /// <summary>Finds a table in the allowed apps or refuses it.</summary>
    public async Task<Table> TableAsync(string tableId, CancellationToken cancellationToken)
    {
        foreach (var app in apps)
        {
            var tables = await TablesAsync(app, cancellationToken).ConfigureAwait(false);
            var table = tables.FirstOrDefault(t => string.Equals(t.Id, tableId, StringComparison.Ordinal));
            if (table is not null)
            {
                return table;
            }
        }

        throw new ToolException($"Table {tableId} is not in an allowed app. Call {listTablesTool} to see the tables you can use.");
    }
}
