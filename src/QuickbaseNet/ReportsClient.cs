using System.Globalization;
using QuickbaseNet.Json;

namespace QuickbaseNet;

/// <summary>Operations on reports.</summary>
public sealed class ReportsClient
{
    private readonly ApiConnection _api;

    internal ReportsClient(ApiConnection api) => _api = api;

    /// <summary>Runs a saved report and returns one page of its records.</summary>
    /// <param name="tableId">Table the report belongs to.</param>
    /// <param name="reportId">Report ID as shown in the report's URL.</param>
    /// <param name="skip">Records to skip.</param>
    /// <param name="top">Most records to return. Quickbase can still return fewer.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    public async Task<RecordPage<Record>> RunAsync(string tableId, string reportId, int? skip = null, int? top = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableId);
        ArgumentException.ThrowIfNullOrWhiteSpace(reportId);

        var path = $"reports/{Uri.EscapeDataString(reportId)}/run?tableId={Uri.EscapeDataString(tableId)}";
        if (skip is not null)
        {
            path += "&skip=" + skip.Value.ToString(CultureInfo.InvariantCulture);
        }

        if (top is not null)
        {
            path += "&top=" + top.Value.ToString(CultureInfo.InvariantCulture);
        }

        var response = await _api.SendAsync(
            "reports.run", tableId, HttpMethod.Post, path, null,
            QuickbaseJsonContext.Default.QueryResponse, cancellationToken).ConfigureAwait(false);

        return _api.ToPage(response);
    }

    /// <summary>Runs a saved report and streams every record, fetching pages as needed.</summary>
    /// <param name="tableId">Table the report belongs to.</param>
    /// <param name="reportId">Report ID as shown in the report's URL.</param>
    /// <param name="pageSize">Records to ask for per request. Quickbase picks when this is null.</param>
    /// <param name="cancellationToken">Cancels the enumeration.</param>
    public IAsyncEnumerable<Record> RunAllAsync(string tableId, string reportId, int? pageSize = null, CancellationToken cancellationToken = default) =>
        Paging.ReadAllAsync((skip, ct) => RunAsync(tableId, reportId, skip, pageSize, ct), 0, _api.Logger, cancellationToken);

    /// <summary>Lists the reports in a table.</summary>
    /// <param name="tableId">Table whose reports to list.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    public async Task<IReadOnlyList<Report>> ListAsync(string tableId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableId);
        return await _api.SendAsync(
            "reports.list", tableId, HttpMethod.Get, "reports?tableId=" + Uri.EscapeDataString(tableId), null,
            QuickbaseJsonContext.Default.ListReport, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Gets one report's metadata.</summary>
    /// <param name="tableId">Table the report belongs to.</param>
    /// <param name="reportId">Report ID as shown in the report's URL.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    public Task<Report> GetAsync(string tableId, string reportId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableId);
        ArgumentException.ThrowIfNullOrWhiteSpace(reportId);
        return _api.SendAsync(
            "reports.get",
            tableId,
            HttpMethod.Get,
            $"reports/{Uri.EscapeDataString(reportId)}?tableId={Uri.EscapeDataString(tableId)}",
            null,
            QuickbaseJsonContext.Default.Report,
            cancellationToken);
    }
}
