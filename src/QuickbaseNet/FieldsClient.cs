using QuickbaseNet.Json;

namespace QuickbaseNet;

/// <summary>Operations on fields.</summary>
public sealed class FieldsClient
{
    private readonly ApiConnection _api;

    internal FieldsClient(ApiConnection api) => _api = api;

    /// <summary>Lists the fields in a table.</summary>
    public async Task<IReadOnlyList<Field>> ListAsync(string tableId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableId);
        return await _api.SendAsync(
            "fields.list", tableId, HttpMethod.Get, "fields?tableId=" + Uri.EscapeDataString(tableId), null,
            QuickbaseJsonContext.Default.ListField, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Gets one field's properties.</summary>
    public async Task<Field> GetAsync(string tableId, int fieldId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableId);
        return await _api.SendAsync(
            "fields.get", tableId, HttpMethod.Get, $"fields/{fieldId}?tableId=" + Uri.EscapeDataString(tableId), null,
            QuickbaseJsonContext.Default.Field, cancellationToken).ConfigureAwait(false);
    }
}
