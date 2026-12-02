using System.Collections;
using System.Text.Json.Serialization;
using QuickbaseNet.Json;

namespace QuickbaseNet;

/// <summary>Field values for one record to create or update, keyed by fid.</summary>
/// <example><code>new RecordData { [6] = "Acme", [7] = 1200m, [8] = new DateOnly(2025, 6, 1) }</code></example>
[JsonConverter(typeof(RecordDataJsonConverter))]
public sealed class RecordData : IEnumerable<KeyValuePair<int, FieldValue>>
{
    private readonly Dictionary<int, FieldValue> _values = [];

    /// <summary>Number of fields set.</summary>
    public int Count => _values.Count;

    /// <summary>Gets or sets a field's value.</summary>
    public FieldValue this[int fid]
    {
        get => _values.TryGetValue(fid, out var value) ? value : FieldValue.Null;
        set => _values[fid] = value;
    }

    /// <summary>Sets a field's value. Lets collection initializers use <c>{ 6, "Acme" }</c>.</summary>
    public void Add(int fid, FieldValue value) => _values.Add(fid, value);

    /// <summary>Removes a field so it is not sent.</summary>
    public bool Remove(int fid) => _values.Remove(fid);

    /// <summary>Whether a field is set, including set to null.</summary>
    public bool Contains(int fid) => _values.ContainsKey(fid);

    /// <inheritdoc />
    public IEnumerator<KeyValuePair<int, FieldValue>> GetEnumerator() => _values.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
