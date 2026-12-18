using QuickbaseNet.Json;

namespace QuickbaseNet;

// Runs one UpsertAsync call: reads rows, packs them into size-limited batches, keeps up to MaxParallelBatches
// requests in flight and folds the results back together in input order.
//
// Progress is tracked as a contiguous prefix of the input: every row before _nextRow is saved. Checkpoints report
// that prefix, never a batch that finished early while one before it is still running, so a caller who persists a
// checkpoint and restarts from it never skips a row.
internal sealed class UpsertRunner
{
    private readonly ApiConnection _api;
    private readonly string _tableId;
    private readonly UpsertOptions _options;
    private readonly Func<RecordData, RecordData> _prepare;
    private readonly CancellationToken _cancellationToken;
    private readonly List<InFlight> _inFlight = [];
    private readonly SortedDictionary<int, Saved> _savedOutOfOrder = [];
    private readonly UpsertAccumulator _result = new();
    private Failure? _failure;
    private int _nextRow;

    public UpsertRunner(ApiConnection api, string tableId, UpsertOptions options, Func<RecordData, RecordData> prepare, CancellationToken cancellationToken)
    {
        _api = api;
        _tableId = tableId;
        _options = options;
        _prepare = prepare;
        _cancellationToken = cancellationToken;
        _nextRow = options.StartAtRow;
    }

    public async Task<UpsertResult> RunAsync(IAsyncEnumerable<RecordData> records)
    {
        try
        {
            await ReadAndSendAsync(records).ConfigureAwait(false);
            while (_inFlight.Count > 0)
            {
                await CompleteOneAsync().ConfigureAwait(false);
            }
        }
        catch
        {
            // Never leave requests running unobserved behind an exception.
            await AbandonInFlightAsync().ConfigureAwait(false);
            throw;
        }

        if (_failure is { } failure)
        {
            foreach (var saved in _savedOutOfOrder)
            {
                _result.Add(saved.Value.Response, saved.Key);
            }

            throw new UpsertException(failure.Error, _result.ToResult(), failure.Start, failure.Rows);
        }

        return _result.ToResult();
    }

    private async Task ReadAndSendAsync(IAsyncEnumerable<RecordData> records)
    {
        using var serializer = new RowSerializer();
        var batch = new UpsertBatch(_tableId, _options);
        var batchStart = _options.StartAtRow;
        var index = 0;

        await foreach (var record in records.WithCancellation(_cancellationToken).ConfigureAwait(false))
        {
            if (index < _options.StartAtRow)
            {
                index++;
                continue;
            }

            if (_failure is not null)
            {
                return;
            }

            var row = _prepare(record ?? throw new InvalidOperationException($"Input row {index + 1} is null."));
            var json = serializer.Serialize(row);

            if (batch.Count > 0 && !batch.Fits(json))
            {
                await DispatchAsync(batch, batchStart).ConfigureAwait(false);
                batch = new UpsertBatch(_tableId, _options);
                batchStart = index;
            }

            if (!batch.Fits(json))
            {
                while (_inFlight.Count > 0)
                {
                    await CompleteOneAsync().ConfigureAwait(false);
                }

                if (_failure is null)
                {
                    throw RowTooLarge(index, json.Length);
                }

                return;
            }

            batch.Add(row, json);
            index++;
            if (batch.Count == _options.BatchSize)
            {
                await DispatchAsync(batch, batchStart).ConfigureAwait(false);
                batch = new UpsertBatch(_tableId, _options);
                batchStart = index;
            }
        }

        if (batch.Count > 0)
        {
            await DispatchAsync(batch, batchStart).ConfigureAwait(false);
        }
    }

    private async Task DispatchAsync(UpsertBatch batch, int start)
    {
        while (_inFlight.Count >= _options.MaxParallelBatches)
        {
            await CompleteOneAsync().ConfigureAwait(false);
        }

        if (_failure is null)
        {
            _inFlight.Add(new InFlight(start, batch.Count, SendAsync(batch)));
        }
    }

    private Task<UpsertResponse> SendAsync(UpsertBatch batch) =>
        _api.SendAsync(
            "records.upsert",
            _tableId,
            HttpMethod.Post,
            "records",
            batch.ToContent(),
            QuickbaseJsonContext.Default.UpsertResponse,
            _cancellationToken,
            RecordsClient.IsReplaySafe(batch.Rows, _options));

    private async Task CompleteOneAsync()
    {
        var done = await Task.WhenAny(_inFlight.Select(static f => f.Task)).ConfigureAwait(false);
        var batch = _inFlight.First(f => f.Task == done);
        _inFlight.Remove(batch);

        try
        {
            var response = await done.ConfigureAwait(false);
            var metadata = response.Metadata;
            Log.BatchUpserted(_api.Logger, batch.Start, metadata.CreatedRecordIds.Count, metadata.UpdatedRecordIds.Count, metadata.UnchangedRecordIds.Count, metadata.LineErrors?.Count ?? 0);
            _savedOutOfOrder[batch.Start] = new Saved(batch.Rows, response);
        }
        catch (Exception ex) when (ex is QuickbaseException or HttpRequestException || (ex is TaskCanceledException && !_cancellationToken.IsCancellationRequested))
        {
            // Keep the earliest failure: it is where a resumed run has to start.
            if (_failure is null || batch.Start < _failure.Start)
            {
                _failure = new Failure(batch.Start, batch.Rows, ex);
            }
        }

        await AdvanceAsync().ConfigureAwait(false);
    }

    private async Task AdvanceAsync()
    {
        while (_savedOutOfOrder.TryGetValue(_nextRow, out var saved) && (_failure is null || _nextRow < _failure.Start))
        {
            _savedOutOfOrder.Remove(_nextRow);
            _result.Add(saved.Response, _nextRow);
            var batchStart = _nextRow;
            _nextRow += saved.Rows;

            if (_options.OnBatchSaved is { } onSaved)
            {
                var batch = new UpsertAccumulator();
                batch.Add(saved.Response, batchStart);
                await onSaved(new UpsertCheckpoint(_nextRow, batchStart, saved.Rows, batch.ToResult()), _cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task AbandonInFlightAsync()
    {
        foreach (var batch in _inFlight)
        {
            try
            {
                await batch.Task.ConfigureAwait(false);
            }
            catch (Exception)
            {
                // The exception already on its way out is the one the caller needs.
            }
        }

        _inFlight.Clear();
    }

    private UpsertException RowTooLarge(int index, int bytes)
    {
        var error = new QuickbaseException(string.Format(
            System.Globalization.CultureInfo.InvariantCulture,
            "Row {0} is {1:N0} bytes as JSON, which does not fit in a request of at most {2:N0} bytes. Quickbase rejects requests over 25 MB; a file attachment over {3:N0} bytes cannot be uploaded through the REST API.",
            index + 1,
            bytes,
            _options.MaxRequestBytes,
            FilesClient.MaxFileSize));

        // Nothing of this row was sent, so resending from it is safe once the row is fixed.
        return new UpsertException(error, _result.ToResult(), index, 1, outcomeUnknown: false);
    }

    private sealed record InFlight(int Start, int Rows, Task<UpsertResponse> Task);

    private sealed record Saved(int Rows, UpsertResponse Response);

    private sealed record Failure(int Start, int Rows, Exception Error);
}

internal sealed class UpsertAccumulator
{
    private readonly List<long> _created = [];
    private readonly List<long> _updated = [];
    private readonly List<long> _unchanged = [];
    private readonly List<Record> _records = [];
    private readonly Dictionary<int, IReadOnlyList<string>> _lineErrors = [];
    private int _processed;

    // offset is the zero-based input index of the batch's first row.
    public void Add(UpsertResponse response, int offset)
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
            _lineErrors[error.Key + offset] = error.Value;
        }
    }

    public UpsertResult ToResult() => new([.. _created], [.. _updated], [.. _unchanged], _processed, new Dictionary<int, IReadOnlyList<string>>(_lineErrors), [.. _records]);
}

// Lets the synchronous overloads share the streaming pipeline without a package dependency.
internal sealed class SyncAsyncEnumerable<T>(IEnumerable<T> source) : IAsyncEnumerable<T>
{
    public IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default) => new Enumerator(source.GetEnumerator(), cancellationToken);

    private sealed class Enumerator(IEnumerator<T> inner, CancellationToken cancellationToken) : IAsyncEnumerator<T>
    {
        public T Current => inner.Current;

        public ValueTask<bool> MoveNextAsync()
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new(inner.MoveNext());
        }

        public ValueTask DisposeAsync()
        {
            inner.Dispose();
            return default;
        }
    }
}
