using QuickbaseNet.Json;

namespace QuickbaseNet;

/// <summary>Operations on tables.</summary>
public sealed class TablesClient
{
    private readonly ApiConnection _api;

    internal TablesClient(ApiConnection api) => _api = api;

    /// <summary>Lists the tables in an app.</summary>
    public async Task<IReadOnlyList<Table>> ListAsync(string appId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appId);
        return await _api.SendAsync(
            "tables.list", null, HttpMethod.Get, "tables?appId=" + Uri.EscapeDataString(appId), null,
            QuickbaseJsonContext.Default.ListTable, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Gets one table's properties.</summary>
    public Task<Table> GetAsync(string appId, string tableId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appId);
        ArgumentException.ThrowIfNullOrWhiteSpace(tableId);
        return _api.SendAsync(
            "tables.get", tableId, HttpMethod.Get, $"tables/{Uri.EscapeDataString(tableId)}?appId={Uri.EscapeDataString(appId)}", null,
            QuickbaseJsonContext.Default.Table, cancellationToken);
    }
}
