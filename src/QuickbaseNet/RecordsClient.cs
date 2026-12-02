using QuickbaseNet.Json;

namespace QuickbaseNet;

/// <summary>Query, upsert and delete operations on records.</summary>
public sealed class RecordsClient
{
    private readonly ApiConnection _api;

    internal RecordsClient(ApiConnection api) => _api = api;

    /// <summary>Runs a query and returns one page of results.</summary>
    public async Task<RecordPage<Record>> QueryAsync(RecordQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentException.ThrowIfNullOrWhiteSpace(query.From, nameof(query));

        var response = await _api.SendAsync(
            "records.query",
            query.From,
            HttpMethod.Post,
            "records/query",
            ApiConnection.Json(query, QuickbaseJsonContext.Default.RecordQuery),
            QuickbaseJsonContext.Default.QueryResponse,
            cancellationToken).ConfigureAwait(false);

        return _api.ToPage(response);
    }

    /// <summary>Runs a query and streams every matching record, fetching pages as needed.</summary>
    /// <remarks><see cref="QueryOptions.Top"/> sets the page size. <see cref="QueryOptions.Skip"/> sets where to start.</remarks>
    public IAsyncEnumerable<Record> QueryAllAsync(RecordQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        return Paging.ReadAllAsync(
            (skip, ct) => QueryAsync(query with { Options = (query.Options ?? new QueryOptions()) with { Skip = skip } }, ct),
            query.Options?.Skip ?? 0,
            _api.Logger,
            cancellationToken);
    }
}
