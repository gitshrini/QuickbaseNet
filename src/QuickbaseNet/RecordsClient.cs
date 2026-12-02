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

    /// <summary>Creates or updates records in batches.</summary>
    /// <remarks>
    /// Nulls are skipped unless <see cref="UpsertOptions.WriteNulls"/> is set. Built-in read-only fields
    /// (1, 2, 4 and 5) are never sent. Record ID# (fid 3) is sent only when it is the merge field.
    /// </remarks>
    public async Task<UpsertResult> UpsertAsync(string tableId, IEnumerable<RecordData> records, UpsertOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableId);
        ArgumentNullException.ThrowIfNull(records);
        options ??= UpsertOptions.Default;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.BatchSize, nameof(options));

        var result = new UpsertAccumulator();
        var batch = new List<RecordData>(Math.Min(options.BatchSize, 1000));
        foreach (var record in records)
        {
            batch.Add(PrepareRow(record, options));
            if (batch.Count == options.BatchSize)
            {
                await SendBatchAsync(tableId, batch, options, result, cancellationToken).ConfigureAwait(false);
                batch = new List<RecordData>(batch.Count);
            }
        }

        if (batch.Count > 0)
        {
            await SendBatchAsync(tableId, batch, options, result, cancellationToken).ConfigureAwait(false);
        }

        return result.ToResult();
    }

    /// <summary>Deletes every record that matches a filter and returns how many were deleted.</summary>
    /// <exception cref="ArgumentException"><paramref name="where"/> is empty. Use a filter that matches everything if you really mean it.</exception>
    public async Task<int> DeleteAsync(string tableId, string where, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableId);
        if (string.IsNullOrWhiteSpace(where))
        {
            throw new ArgumentException("A where clause is required. An empty one would delete every record in the table.", nameof(where));
        }

        var response = await _api.SendAsync(
            "records.delete",
            tableId,
            HttpMethod.Delete,
            "records",
            ApiConnection.Json(new DeleteRequest { From = tableId, Where = where }, QuickbaseJsonContext.Default.DeleteRequest),
            QuickbaseJsonContext.Default.DeleteResponse,
            cancellationToken).ConfigureAwait(false);

        return response.NumberDeleted;
    }

    private async Task SendBatchAsync(string tableId, List<RecordData> batch, UpsertOptions options, UpsertAccumulator result, CancellationToken cancellationToken)
    {
        var request = new UpsertRequest
        {
            To = tableId,
            Data = batch,
            MergeFieldId = options.MergeFieldId,
            FieldsToReturn = options.FieldsToReturn,
        };

        var response = await _api.SendAsync(
            "records.upsert",
            tableId,
            HttpMethod.Post,
            "records",
            ApiConnection.Json(request, QuickbaseJsonContext.Default.UpsertRequest),
            QuickbaseJsonContext.Default.UpsertResponse,
            cancellationToken).ConfigureAwait(false);

        var metadata = response.Metadata;
        Log.BatchUpserted(_api.Logger, result.RowsSent, metadata.CreatedRecordIds.Count, metadata.UpdatedRecordIds.Count, metadata.UnchangedRecordIds.Count, metadata.LineErrors?.Count ?? 0);
        result.Add(response, batch.Count);
    }

    private static RecordData PrepareRow(RecordData source, UpsertOptions options)
    {
        var row = new RecordData();
        foreach (var field in source)
        {
            var skip = field.Key switch
            {
                // Date Created, Date Modified, Record Owner and Last Modified By. Quickbase rejects the whole row if any is sent.
                1 or 2 or 4 or 5 => true,

                // Sending Record ID# while merging on another field makes Quickbase try to match on both.
                // With no merge field set, the table's key field applies, and that is fid 3 unless someone changed it.
                3 => field.Value.IsNull || options.MergeFieldId is not (null or 3),
                _ => field.Value.IsNull && !options.WriteNulls,
            };

            if (!skip)
            {
                row[field.Key] = field.Value;
            }
        }

        return row;
    }

    private sealed class UpsertAccumulator
    {
        private readonly List<long> _created = [];
        private readonly List<long> _updated = [];
        private readonly List<long> _unchanged = [];
        private readonly List<Record> _records = [];
        private readonly Dictionary<int, IReadOnlyList<string>> _lineErrors = [];
        private int _processed;

        public int RowsSent { get; private set; }

        public void Add(UpsertResponse response, int rows)
        {
            var metadata = response.Metadata;
            _created.AddRange(metadata.CreatedRecordIds);
            _updated.AddRange(metadata.UpdatedRecordIds);
            _unchanged.AddRange(metadata.UnchangedRecordIds);
            _records.AddRange(response.Data);
            _processed += metadata.TotalNumberOfRecordsProcessed;

            // Quickbase numbers lineErrors from 1 within each request. Shift them so row numbers
            // point into the caller's full input rather than into whichever batch failed.
            foreach (var error in metadata.LineErrors ?? [])
            {
                _lineErrors[error.Key + RowsSent] = error.Value;
            }

            RowsSent += rows;
        }

        public UpsertResult ToResult() => new(_created, _updated, _unchanged, _processed, _lineErrors, _records);
    }
}
