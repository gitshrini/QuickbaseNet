namespace QuickbaseNet;

/// <summary>Progress passed to <see cref="UpsertOptions.OnBatchSaved"/>.</summary>
/// <param name="NextRow">Every row before this index is saved. Pass it as <see cref="UpsertOptions.StartAtRow"/> to resume.</param>
/// <param name="BatchStartRow">Index of the saved batch's first row.</param>
/// <param name="BatchRowCount">Rows in the saved batch.</param>
/// <param name="Batch">The batch's result.</param>
public sealed record UpsertCheckpoint(int NextRow, int BatchStartRow, int BatchRowCount, UpsertResult Batch);
