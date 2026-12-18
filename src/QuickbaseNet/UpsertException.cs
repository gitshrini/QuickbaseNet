using System.Globalization;

namespace QuickbaseNet;

/// <summary>Thrown when an upsert batch fails after zero or more earlier batches were saved.</summary>
/// <remarks>
/// <para>
/// <see cref="Completed"/> holds what the earlier batches created and updated, so a failure part way through a large
/// write does not lose track of records that were saved. Rows before <see cref="FailedRowIndex"/> are saved; rows from
/// <see cref="FailedRowIndex"/> + <see cref="FailedRowCount"/> on were never sent.
/// </para>
/// <para>
/// When <see cref="OutcomeUnknown"/> is false, Quickbase rejected the failed batch and saved none of it, so sending the
/// input again from <see cref="FailedRowIndex"/> is safe. When it is true the batch may have been saved before the
/// connection or gateway failed. Resending it is safe only with a merge field; without one, check for the batch's
/// records first or they may be created twice.
/// </para>
/// <para>The response details (<see cref="QuickbaseException.StatusCode"/> and the rest) come from the failed request and are null when no response arrived.</para>
/// </remarks>
public sealed class UpsertException : QuickbaseException
{
    internal UpsertException(Exception innerException, UpsertResult completed, int failedRowIndex, int failedRowCount, bool? outcomeUnknown = null)
        : base(FormatMessage(innerException, failedRowIndex, failedRowCount), innerException, innerException as QuickbaseException)
    {
        Completed = completed;
        FailedRowIndex = failedRowIndex;
        FailedRowCount = failedRowCount;
        OutcomeUnknown = outcomeUnknown ?? IsOutcomeUnknown(innerException);
    }

    /// <summary>Results of the batches that were saved before the failure.</summary>
    /// <remarks>Line error row numbers point into the full input, as they do in a successful result.</remarks>
    public UpsertResult Completed { get; }

    /// <summary>Zero-based index in the input of the first row of the batch that failed.</summary>
    public int FailedRowIndex { get; }

    /// <summary>Rows in the batch that failed.</summary>
    public int FailedRowCount { get; }

    /// <summary>Whether the failed batch may have been saved anyway.</summary>
    /// <remarks>True when no response arrived or a gateway answered 502, 503 or 504. False when Quickbase rejected the request.</remarks>
    public bool OutcomeUnknown { get; }

    private static bool IsOutcomeUnknown(Exception error) =>
        error is not QuickbaseException { StatusCode: { } status } || (int)status is 502 or 503 or 504;

    private static string FormatMessage(Exception error, int index, int count) =>
        string.Format(
            CultureInfo.InvariantCulture,
            count == 1 ? "Upsert failed at row {0} of the input; earlier batches were saved. {2}" : "Upsert failed at rows {0} to {1} of the input; earlier batches were saved. {2}",
            index + 1,
            index + count,
            error.Message);
}
