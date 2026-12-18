using System.Collections;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using QuickbaseNet.Json;

namespace QuickbaseNet;

/// <summary>One Quickbase record as a read-only map of fid to value.</summary>
/// <remarks>
/// Values are the unwrapped <c>value</c> of each field. Getters return null when a field is missing or empty
/// and accept numbers that arrive as strings.
/// </remarks>
[JsonConverter(typeof(RecordJsonConverter))]
public sealed class Record : IReadOnlyDictionary<int, JsonElement>
{
    private readonly Dictionary<int, JsonElement> _values;

    /// <summary>Creates a record from fid and value pairs.</summary>
    public Record(IEnumerable<KeyValuePair<int, JsonElement>> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        _values = [];
        foreach (var pair in values)
        {
            _values[pair.Key] = pair.Value;
        }
    }

    internal Record(Dictionary<int, JsonElement> values) => _values = values;

    /// <summary>Record ID# (fid 3).</summary>
    /// <remarks>Null when it was not selected.</remarks>
    public long? Rid => GetInt64(3);

    /// <inheritdoc />
    public int Count => _values.Count;

    /// <inheritdoc />
    public IEnumerable<int> Keys => _values.Keys;

    /// <inheritdoc />
    public IEnumerable<JsonElement> Values => _values.Values;

    /// <inheritdoc />
    public JsonElement this[int key] => _values[key];

    /// <summary>Reads a field as <typeparamref name="T"/>.</summary>
    /// <remarks>Supports strings, numeric types, booleans, dates, <see cref="FileAttachment"/>, <see cref="JsonElement"/> and their nullable forms.</remarks>
    /// <exception cref="NotSupportedException">The type is not one of the supported types. Use the overload that takes a <see cref="JsonTypeInfo{T}"/>.</exception>
    public T? Get<T>(int fid) => _values.TryGetValue(fid, out var value) ? FieldConvert.To<T>(value, fid) : default;

    /// <summary>Reads a field with System.Text.Json metadata, for types such as user fields or custom shapes.</summary>
    public T? Get<T>(int fid, JsonTypeInfo<T> typeInfo)
    {
        ArgumentNullException.ThrowIfNull(typeInfo);
        return _values.TryGetValue(fid, out var value) && !FieldConvert.IsEmpty(value) ? value.Deserialize(typeInfo) : default;
    }

    /// <summary>Reads a field as text.</summary>
    /// <remarks>Numbers and booleans come back in their JSON form.</remarks>
    public string? GetString(int fid) => _values.TryGetValue(fid, out var value) ? FieldConvert.ToString(value) : null;

    /// <summary>Reads a numeric field.</summary>
    public decimal? GetDecimal(int fid) => _values.TryGetValue(fid, out var value) ? FieldConvert.ToDecimal(value, fid) : null;

    /// <summary>Reads a whole-number field such as a record ID.</summary>
    public long? GetInt64(int fid) => _values.TryGetValue(fid, out var value) ? FieldConvert.ToInt64(value, fid) : null;

    /// <summary>Reads a checkbox field.</summary>
    public bool? GetBoolean(int fid) => _values.TryGetValue(fid, out var value) ? FieldConvert.ToBoolean(value, fid) : null;

    /// <summary>Reads a date field.</summary>
    /// <remarks>The time part is always midnight.</remarks>
    public DateTime? GetDate(int fid) => _values.TryGetValue(fid, out var value) ? FieldConvert.ToDate(value, fid) : null;

    /// <summary>Reads a date/time field.</summary>
    public DateTimeOffset? GetDateTime(int fid) => _values.TryGetValue(fid, out var value) ? FieldConvert.ToDateTime(value, fid) : null;

    /// <summary>Reads a file attachment field.</summary>
    /// <remarks>Null when the field is missing or holds no file. Pass a version number to <see cref="FilesClient.DownloadAsync"/> to get the contents.</remarks>
    public FileAttachment? GetFile(int fid) => _values.TryGetValue(fid, out var value) ? FieldConvert.ToFile(value, fid) : null;

    /// <inheritdoc />
    public bool ContainsKey(int key) => _values.ContainsKey(key);

    /// <inheritdoc />
    public bool TryGetValue(int key, out JsonElement value) => _values.TryGetValue(key, out value);

    /// <inheritdoc />
    public IEnumerator<KeyValuePair<int, JsonElement>> GetEnumerator() => _values.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
