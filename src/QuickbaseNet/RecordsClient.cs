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
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxRequestBytes, nameof(options));

        var result = new UpsertAccumulator();
        var batch = new UpsertBatch(tableId, options);
        using var serializer = new RowSerializer();
        foreach (var record in records)
        {
            var row = PrepareRow(record, options);
            var json = serializer.Serialize(row);

            if (batch.Count > 0 && !batch.Fits(json))
            {
                await SendBatchAsync(batch, result, cancellationToken).ConfigureAwait(false);
                batch = new UpsertBatch(tableId, options);
            }

            if (!batch.Fits(json))
            {
                throw RowTooLarge(result, json.Length, options);
            }

            batch.Add(row, json);
            if (batch.Count == options.BatchSize)
            {
                await SendBatchAsync(batch, result, cancellationToken).ConfigureAwait(false);
                batch = new UpsertBatch(tableId, options);
            }
        }

        if (batch.Count > 0)
        {
            await SendBatchAsync(batch, result, cancellationToken).ConfigureAwait(false);
        }

        return result.ToResult();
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

    private static UpsertException RowTooLarge(UpsertAccumulator result, int bytes, UpsertOptions options)
    {
        var error = new QuickbaseException(string.Format(
            System.Globalization.CultureInfo.InvariantCulture,
            "Row {0} is {1:N0} bytes as JSON, which does not fit in a request of at most {2:N0} bytes. Quickbase rejects requests over 25 MB; a file attachment over {3:N0} bytes cannot be uploaded through the REST API.",
            result.RowsSent + 1,
            bytes,
            options.MaxRequestBytes,
            FilesClient.MaxFileSize));

        // Nothing of this row was sent, so resending from it is safe once the row is fixed.
        return new UpsertException(error, result.ToResult(), result.RowsSent, 1, outcomeUnknown: false);
    }

    private async Task SendBatchAsync(UpsertBatch batch, UpsertAccumulator result, CancellationToken cancellationToken)
    {
        UpsertResponse response;
        try
        {
            response = await _api.SendAsync(
                "records.upsert",
                batch.TableId,
                HttpMethod.Post,
                "records",
                batch.ToContent(),
                QuickbaseJsonContext.Default.UpsertResponse,
                cancellationToken,
                IsReplaySafe(batch.Rows, batch.Options)).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is QuickbaseException or HttpRequestException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // Without this the caller would lose which records the earlier batches created, and a blind
            // retry of the whole input would create them again.
            throw new UpsertException(ex, result.ToResult(), result.RowsSent, batch.Count);
        }

        var metadata = response.Metadata;
        Log.BatchUpserted(_api.Logger, result.RowsSent, metadata.CreatedRecordIds.Count, metadata.UpdatedRecordIds.Count, metadata.UnchangedRecordIds.Count, metadata.LineErrors?.Count ?? 0);
        result.Add(response, batch.Count);
    }

    // A repeat of the batch is harmless when every row is matched to an existing or merge-keyed record.
    // Rows that create records with no merge field, and file values, which add a version on every write,
    // would be saved twice if a request that Quickbase did process were sent again.
    private static bool IsReplaySafe(List<RecordData> batch, UpsertOptions options)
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
