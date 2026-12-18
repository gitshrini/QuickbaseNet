namespace QuickbaseNet;

/// <summary>Progress reported by <see cref="UpsertOptions.OnBatchSaved"/> after each batch is saved.</summary>
/// <param name="NextRow">
/// Zero-based index of the first input row not yet known to be saved. Every row before it is saved. Persist it and pass
/// it as <see cref="UpsertOptions.StartAtRow"/> to resume after a crash.
/// </param>
/// <param name="BatchStartRow">Zero-based index of the saved batch's first row.</param>
/// <param name="BatchRowCount">Rows in the saved batch.</param>
/// <param name="Batch">What the batch created and updated. Line error row numbers point into the full input.</param>
public sealed record UpsertCheckpoint(int NextRow, int BatchStartRow, int BatchRowCount, UpsertResult Batch);
