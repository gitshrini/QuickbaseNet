using System.Globalization;
using System.Text.Json;

namespace QuickbaseNet;

/// <summary>A value to write to a field or compare in a filter.</summary>
/// <remarks>
/// Converts implicitly from the usual CLR types. <see cref="DateTime"/> and <see cref="DateTimeOffset"/> are written as
/// ISO 8601 in UTC, with unspecified kinds treated as UTC. Use <see cref="Date(DateTime)"/> for date fields.
/// </remarks>
public readonly struct FieldValue : IEquatable<FieldValue>
{
    private readonly object? _value;

    private FieldValue(object value) => _value = value;

    /// <summary>A value that clears the field.</summary>
    public static FieldValue Null => default;

    /// <summary>Whether the value is null.</summary>
    public bool IsNull => _value is null;

    // Each write of a file adds a version, so repeating a request that carries one stores the file twice.
    internal bool IsFile => _value is FileUpload;

    /// <summary>Creates a date value written as <c>yyyy-MM-dd</c>.</summary>
    public static FieldValue Date(DateTime date) => new(new DateOnlyValue(date.Date));

    /// <summary>Creates a file to upload to a file attachment field. Each upload adds a new version.</summary>
    /// <remarks>The content is sent base64 encoded inside the request body, which grows it by a third.</remarks>
    public static FieldValue File(string fileName, byte[] content)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(content);
        return new(new FileUpload(fileName, content));
    }

    /// <summary>Creates a value from text.</summary>
    public static implicit operator FieldValue(string? value) => value is null ? Null : new(value);

    /// <summary>Creates a value from a number.</summary>
    public static implicit operator FieldValue(int value) => new((decimal)value);

    /// <summary>Creates a value from a number.</summary>
    public static implicit operator FieldValue(long value) => new((decimal)value);

    /// <summary>Creates a value from a number.</summary>
    public static implicit operator FieldValue(decimal value) => new(value);

    /// <summary>Creates a value from a number.</summary>
    public static implicit operator FieldValue(double value) => new(value);

    /// <summary>Creates a checkbox value.</summary>
    public static implicit operator FieldValue(bool value) => new(value);

    /// <summary>Creates a date/time value written as ISO 8601 in UTC.</summary>
    public static implicit operator FieldValue(DateTime value) =>
        new(new DateTimeOffset(value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(value, DateTimeKind.Utc) : value));

    /// <summary>Creates a date/time value written as ISO 8601 in UTC.</summary>
    public static implicit operator FieldValue(DateTimeOffset value) => new(value);

#if NET
    /// <summary>Creates a date value written as <c>yyyy-MM-dd</c>.</summary>
    public static implicit operator FieldValue(DateOnly value) => Date(value.ToDateTime(TimeOnly.MinValue));
#endif

    /// <summary>Creates a multi-select text or list value.</summary>
    public static implicit operator FieldValue(string[]? values) => values is null ? Null : new(values);

    /// <summary>Wraps JSON that is written as is, for field types without a dedicated conversion.</summary>
    public static implicit operator FieldValue(JsonElement value) =>
        value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ? Null : new(value.Clone());

    /// <summary>Creates a value from a boxed CLR value of any supported type.</summary>
    /// <exception cref="NotSupportedException">The type has no conversion.</exception>
    public static FieldValue From(object? value) => value switch
    {
        null => Null,
        FieldValue field => field,
        string text => text,
        int number => number,
        long number => number,
        decimal number => number,
        double number => number,
        float number => (double)number,
        short number => (int)number,
        bool flag => flag,
        DateTime date => date,
        DateTimeOffset date => date,
#if NET
        DateOnly date => date,
#else
        // An app on .NET 6+ can still get this build, so recognize DateOnly without referencing it.
        IFormattable date when date.GetType().FullName == "System.DateOnly" =>
            Date(DateTime.ParseExact(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "yyyy-MM-dd", CultureInfo.InvariantCulture)),
#endif
        string[] list => list,
        IEnumerable<string> list => list.ToArray(),
        JsonElement json => json,
        _ => throw new NotSupportedException($"Cannot write a {value.GetType().Name} to a Quickbase field."),
    };

    /// <summary>Returns the value as Quickbase expects it inside a filter, formatted with the invariant culture.</summary>
    public override string ToString() => _value switch
    {
        null => "",
        string text => text,
        decimal number => number.ToString(CultureInfo.InvariantCulture),
        double number => number.ToString("R", CultureInfo.InvariantCulture),
        bool flag => flag ? "true" : "false",
        DateOnlyValue date => date.ToString(),
        FileUpload file => file.FileName,
        DateTimeOffset date => FormatDateTime(date),
        string[] list => string.Join(";", list),
        JsonElement json => json.ValueKind == JsonValueKind.String ? json.GetString()! : json.GetRawText(),
        _ => _value.ToString() ?? "",
    };

    /// <inheritdoc />
    public bool Equals(FieldValue other) => _value switch
    {
        string[] list => other._value is string[] otherList && list.SequenceEqual(otherList),
        JsonElement json => other._value is JsonElement otherJson && json.GetRawText() == otherJson.GetRawText(),
        _ => Equals(_value, other._value),
    };

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is FieldValue other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => _value?.GetHashCode() ?? 0;

    /// <summary>Compares two values.</summary>
    public static bool operator ==(FieldValue left, FieldValue right) => left.Equals(right);

    /// <summary>Compares two values.</summary>
    public static bool operator !=(FieldValue left, FieldValue right) => !left.Equals(right);

    internal void WriteTo(Utf8JsonWriter writer)
    {
        switch (_value)
        {
            case null:
                writer.WriteNullValue();
                break;
            case decimal number:
                writer.WriteNumberValue(number);
                break;
            case double number:
                writer.WriteNumberValue(number);
                break;
            case bool flag:
                writer.WriteBooleanValue(flag);
                break;
            case string[] list:
                writer.WriteStartArray();
                foreach (var item in list)
                {
                    writer.WriteStringValue(item);
                }

                writer.WriteEndArray();
                break;
            case JsonElement json:
                json.WriteTo(writer);
                break;
            case FileUpload file:
                // Quickbase needs plain base64 with no line breaks, which is what the writer produces.
                writer.WriteStartObject();
                writer.WriteString("fileName", file.FileName);
                writer.WriteBase64String("data", file.Content);
                writer.WriteEndObject();
                break;
            default:
                writer.WriteStringValue(ToString());
                break;
        }
    }

    private static string FormatDateTime(DateTimeOffset value) =>
        value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    private sealed record FileUpload(string FileName, byte[] Content);

    // Kept apart from DateTime so a date at midnight is never confused with a timestamp.
    private sealed record DateOnlyValue(DateTime Value)
    {
        public override string ToString() => Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }
}
