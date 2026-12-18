using System.Globalization;

namespace QuickbaseNet;

/// <summary>Thrown when an upsert batch fails. Carries what the earlier batches saved and where to resume.</summary>
/// <remarks>
/// Rows before <see cref="FailedRowIndex"/> were saved. If <see cref="OutcomeUnknown"/> is false, nothing from the failed
/// batch was saved and resending from <see cref="FailedRowIndex"/> is safe. If it is true, resend only with a merge field.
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

    /// <summary>Results of the batches saved before the failure.</summary>
    public UpsertResult Completed { get; }

    /// <summary>Zero-based input index of the failed batch's first row.</summary>
    public int FailedRowIndex { get; }

    /// <summary>Rows in the failed batch.</summary>
    public int FailedRowCount { get; }

    /// <summary>True when the failed batch may have been saved anyway (no response, or a 502, 503 or 504).</summary>
    public bool OutcomeUnknown { get; }

    private static bool IsOutcomeUnknown(Exception error) =>
        error is not QuickbaseException { StatusCode: { } status } || (int)status is 502 or 503 or 504;

    private static string FormatMessage(Exception error, int index, int count) =>
        string.Format(
            CultureInfo.InvariantCulture,
            count == 1 ? "Upsert failed at row {0}. {2}" : "Upsert failed at rows {0}-{1}. {2}",
            index + 1,
            index + count,
            error.Message);
}
