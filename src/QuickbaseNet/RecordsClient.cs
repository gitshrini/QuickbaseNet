using System.Runtime.CompilerServices;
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

    /// <summary>Runs a query and maps one page of results to <typeparamref name="T"/>.</summary>
    /// <remarks>Selects the mapped fids when <see cref="RecordQuery.Select"/> is null.</remarks>
    public Task<RecordPage<T>> QueryAsync<T>(RecordQuery query, CancellationToken cancellationToken = default)
        where T : IRecordMapped<T>, new()
        => QueryAsync(query, RecordMapper.For<T>(), cancellationToken);

    /// <summary>Runs a query and maps one page of results with the given mapper.</summary>
    public async Task<RecordPage<T>> QueryAsync<T>(RecordQuery query, RecordMapper<T> mapper, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mapper);
        var page = await QueryAsync(SelectMapped(query, mapper), cancellationToken).ConfigureAwait(false);
        return new RecordPage<T>([.. page.Records.Select(mapper.Read)], page.Fields, page.TotalRecords, page.Skip);
    }

    /// <summary>Streams every matching record mapped to <typeparamref name="T"/>.</summary>
    public IAsyncEnumerable<T> QueryAllAsync<T>(RecordQuery query, CancellationToken cancellationToken = default)
        where T : IRecordMapped<T>, new()
        => QueryAllAsync(query, RecordMapper.For<T>(), cancellationToken);

    /// <summary>Streams every matching record mapped with the given mapper.</summary>
    public async IAsyncEnumerable<T> QueryAllAsync<T>(RecordQuery query, RecordMapper<T> mapper, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mapper);
        await foreach (var record in QueryAllAsync(SelectMapped(query, mapper), cancellationToken).ConfigureAwait(false))
        {
            yield return mapper.Read(record);
        }
    }

    /// <summary>Streams every matching record in Record ID# order, paging by key rather than offset.</summary>
    /// <remarks>
    /// Unlike offset paging, records deleted or edited mid-read can't cause skips. <see cref="RecordQuery.SortBy"/> and
    /// <see cref="RecordQuery.GroupBy"/> must be null; fid 3 is added to <see cref="RecordQuery.Select"/>. Pass the last
    /// Record ID# processed as <paramref name="afterRecordId"/> to resume.
    /// </remarks>
    public async IAsyncEnumerable<Record> QueryAllByRecordIdAsync(RecordQuery query, long afterRecordId = 0, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentException.ThrowIfNullOrWhiteSpace(query.From, nameof(query));
        if (query.SortBy is not null || query.GroupBy is not null)
        {
            throw new ArgumentException("SortBy and GroupBy must be null; results are ordered by Record ID#.", nameof(query));
        }

        var select = query.Select is null || query.Select.Contains(3) ? query.Select : [.. query.Select, 3];
        var options = (query.Options ?? new QueryOptions()) with { Skip = null };
        var last = afterRecordId;
        while (true)
        {
            var after = Filter.Fid(3).Over(last).ToString();
            var page = await QueryAsync(
                query with
                {
                    Where = string.IsNullOrWhiteSpace(query.Where) ? after : "(" + query.Where + ")AND" + after,
                    Select = select,
                    SortBy = [Sort.Asc(3)],
                    Options = options,
                },
                cancellationToken).ConfigureAwait(false);

            foreach (var record in page.Records)
            {
                last = record.Rid ?? throw new InvalidOperationException("Record ID# (fid 3) missing from results; include it in Select.");
                yield return record;
            }

            // TotalRecords counts only what remains after the key.
            if (page.Records.Count == 0 || page.Records.Count >= page.TotalRecords)
            {
                yield break;
            }
        }
    }

    /// <summary>Streams every matching record in Record ID# order, mapped to <typeparamref name="T"/>.</summary>
    public async IAsyncEnumerable<T> QueryAllByRecordIdAsync<T>(RecordQuery query, long afterRecordId = 0, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        where T : IRecordMapped<T>, new()
    {
        var mapper = RecordMapper.For<T>();
        await foreach (var record in QueryAllByRecordIdAsync(SelectMapped(query, mapper), afterRecordId, cancellationToken).ConfigureAwait(false))
        {
            yield return mapper.Read(record);
        }
    }

    /// <summary>Creates or updates records in batches.</summary>
    /// <remarks>
    /// Nulls are skipped unless <see cref="UpsertOptions.WriteNulls"/> is set. Built-in read-only fields
    /// (1, 2, 4 and 5) are never sent. Record ID# (fid 3) is sent only when it is the merge field.
    /// </remarks>
    public Task<UpsertResult> UpsertAsync(string tableId, IEnumerable<RecordData> records, UpsertOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(records);
        return UpsertAsync(tableId, new SyncAsyncEnumerable<RecordData>(records), options, cancellationToken);
    }

    /// <summary>Creates or updates records from an async source, in batches.</summary>
    /// <remarks>Row numbers in results and errors count from the start of the source, including rows skipped by <see cref="UpsertOptions.StartAtRow"/>.</remarks>
    public Task<UpsertResult> UpsertAsync(string tableId, IAsyncEnumerable<RecordData> records, UpsertOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableId);
        ArgumentNullException.ThrowIfNull(records);
        options ??= UpsertOptions.Default;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.BatchSize, nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxRequestBytes, nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxParallelBatches, nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegative(options.StartAtRow, nameof(options));
        if (options.MaxParallelBatches > 1 && options.MergeFieldId is null)
        {
            // Out-of-order completion can leave saved rows past the resume point.
            throw new ArgumentException("MaxParallelBatches above 1 requires MergeFieldId.", nameof(options));
        }

        var runner = new UpsertRunner(_api, tableId, options, row => PrepareRow(row, options), cancellationToken);
        return runner.RunAsync(records);
    }

    /// <summary>Creates or updates mapped objects from an async source, in batches.</summary>
    public Task<UpsertResult> UpsertAsync<T>(string tableId, IAsyncEnumerable<T> records, UpsertOptions? options = null, CancellationToken cancellationToken = default)
        where T : IRecordMapped<T>, new()
    {
        ArgumentNullException.ThrowIfNull(records);
        return UpsertAsync(tableId, MapAsync(records, RecordMapper.For<T>(), cancellationToken), options, cancellationToken);
    }

    /// <summary>Creates or updates mapped objects in batches.</summary>
    /// <remarks>Properties marked <see cref="FidAttribute.ReadOnly"/> are not sent. The other write rules match the <see cref="RecordData"/> overload.</remarks>
    public Task<UpsertResult> UpsertAsync<T>(string tableId, IEnumerable<T> records, UpsertOptions? options = null, CancellationToken cancellationToken = default)
        where T : IRecordMapped<T>, new()
        => UpsertAsync(tableId, records, RecordMapper.For<T>(), options, cancellationToken);

    /// <summary>Creates or updates objects in batches using the given mapper.</summary>
    public Task<UpsertResult> UpsertAsync<T>(string tableId, IEnumerable<T> records, RecordMapper<T> mapper, UpsertOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(mapper);
        return UpsertAsync(tableId, records.Select(item => ToData(item, mapper)), options, cancellationToken);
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

    private static RecordQuery SelectMapped<T>(RecordQuery query, RecordMapper<T> mapper)
    {
        ArgumentNullException.ThrowIfNull(query);
        return query.Select is null ? query with { Select = mapper.Fids } : query;
    }

    private static RecordData ToData<T>(T item, RecordMapper<T> mapper)
    {
        var data = new RecordData();
        mapper.Write(item, data);
        return data;
    }

    private static async IAsyncEnumerable<RecordData> MapAsync<T>(IAsyncEnumerable<T> items, RecordMapper<T> mapper, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var item in items.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            yield return ToData(item, mapper);
        }
    }

    // Safe to resend only if no row creates a record without a merge field and no row writes a file.
    internal static bool IsReplaySafe(List<RecordData> batch, UpsertOptions options)
    {
        var mergesOnOtherField = options.MergeFieldId is { } merge && merge != 3;
        foreach (var row in batch)
        {
            if (!mergesOnOtherField && !row.Contains(3))
            {
                return false;
            }

            foreach (var field in row)
            {
                if (field.Value.IsFile)
                {
                    return false;
                }
            }
        }

        return true;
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
                // With no merge field set the table's key field applies. That is fid 3 unless someone changed it.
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
}
