using System.Globalization;
using System.Text.Json;

namespace QuickbaseNet;

// Quickbase is loose about types on the wire: numeric formula fields can arrive as strings,
// empty fields arrive as "" or null and dates use a different shape than date/times.
// Every read goes through here so typed getters, mappers and the reflection fallback agree.
internal static class FieldConvert
{
    private const NumberStyles NumberStyle = NumberStyles.Float | NumberStyles.AllowThousands;

    public static bool IsEmpty(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Undefined or JsonValueKind.Null => true,
        JsonValueKind.String => value.GetString()!.Length == 0,
        _ => false,
    };

    public static string? ToString(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Undefined or JsonValueKind.Null => null,
        JsonValueKind.String => value.GetString(),
        _ => value.GetRawText(),
    };

    public static decimal? ToDecimal(JsonElement value, int fid)
    {
        if (IsEmpty(value))
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var number))
        {
            return number;
        }

        var text = value.ValueKind == JsonValueKind.Number ? value.GetRawText() : value.GetString();
        return value.ValueKind is JsonValueKind.Number or JsonValueKind.String
            && decimal.TryParse(text, NumberStyle, CultureInfo.InvariantCulture, out number)
            ? number
            : throw Invalid(fid, value, "a number");
    }

    public static long? ToInt64(JsonElement value, int fid)
    {
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var whole))
        {
            return whole;
        }

        var number = ToDecimal(value, fid);
        return number is null ? null
            : decimal.Truncate(number.Value) == number.Value ? (long)number.Value
            : throw Invalid(fid, value, "a whole number");
    }

    public static double? ToDouble(JsonElement value, int fid)
    {
        if (IsEmpty(value))
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number)
        {
            return value.GetDouble();
        }

        return value.ValueKind == JsonValueKind.String && double.TryParse(value.GetString(), NumberStyle, CultureInfo.InvariantCulture, out var number)
            ? number
            : throw Invalid(fid, value, "a number");
    }

    public static bool? ToBoolean(JsonElement value, int fid) => value.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Undefined or JsonValueKind.Null => null,
        JsonValueKind.Number => value.GetRawText() != "0",
        JsonValueKind.String => value.GetString() switch
        {
            "" => null,
            "1" => true,
            "0" => false,
            var text when bool.TryParse(text, out var flag) => flag,
            _ => throw Invalid(fid, value, "a checkbox value"),
        },
        _ => throw Invalid(fid, value, "a checkbox value"),
    };

    public static DateTime? ToDate(JsonElement value, int fid) => ToDateTime(value, fid)?.DateTime.Date;

    public static DateTimeOffset? ToDateTime(JsonElement value, int fid)
    {
        if (IsEmpty(value))
        {
            return null;
        }

        // Date fields come back as "2025-03-14" and date/time fields as ISO 8601 in UTC.
        // Some older endpoints and formula fields still use milliseconds since the epoch.
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var epochMs))
        {
            return DateTimeOffset.FromUnixTimeMilliseconds(epochMs);
        }

        return value.ValueKind == JsonValueKind.String
            && DateTimeOffset.TryParse(value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
            ? parsed
            : throw Invalid(fid, value, "a date");
    }

    public static string[]? ToStringArray(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Array => [.. value.EnumerateArray().Select(item => ToString(item) ?? "")],
        _ when IsEmpty(value) => null,
        _ => [ToString(value)!],
    };

    public static FileAttachment? ToFile(JsonElement value, int fid)
    {
        if (IsEmpty(value))
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.Object)
        {
            throw Invalid(fid, value, "a file attachment");
        }

        // An empty attachment field comes back as {"url":"","versions":[]}.
        var file = value.Deserialize(Json.QuickbaseJsonContext.Default.FileAttachment);
        return file is null || file.Versions.Count == 0 ? null : file;
    }

    public static T? To<T>(JsonElement value, int fid)
    {
        // typeof(T) checks fold to constants when the JIT or AOT compiler specializes for value types.
        if (typeof(T) == typeof(string))
        {
            return As<T>(ToString(value));
        }

        if (typeof(T) == typeof(JsonElement))
        {
            return (T)(object)value;
        }

        if (typeof(T) == typeof(long) || typeof(T) == typeof(long?))
        {
            return As<T>(ToInt64(value, fid));
        }

        if (typeof(T) == typeof(int) || typeof(T) == typeof(int?))
        {
            return As<T>(checked((int?)ToInt64(value, fid)));
        }

        if (typeof(T) == typeof(decimal) || typeof(T) == typeof(decimal?))
        {
            return As<T>(ToDecimal(value, fid));
        }

        if (typeof(T) == typeof(double) || typeof(T) == typeof(double?))
        {
            return As<T>(ToDouble(value, fid));
        }

        if (typeof(T) == typeof(bool) || typeof(T) == typeof(bool?))
        {
            return As<T>(ToBoolean(value, fid));
        }

        if (typeof(T) == typeof(DateTimeOffset) || typeof(T) == typeof(DateTimeOffset?))
        {
            return As<T>(ToDateTime(value, fid));
        }

        if (typeof(T) == typeof(DateTime) || typeof(T) == typeof(DateTime?))
        {
            return As<T>(ToDateTime(value, fid)?.UtcDateTime);
        }

#if NET
        if (typeof(T) == typeof(DateOnly) || typeof(T) == typeof(DateOnly?))
        {
            return As<T>(ToDate(value, fid) is { } date ? DateOnly.FromDateTime(date) : null);
        }
#endif

        if (typeof(T) == typeof(string[]))
        {
            return As<T>(ToStringArray(value));
        }

        if (typeof(T) == typeof(FileAttachment))
        {
            return As<T>(ToFile(value, fid));
        }

        throw new NotSupportedException(
            $"Record.Get<{typeof(T).Name}> is not supported. Pass a JsonTypeInfo<{typeof(T).Name}> from your JsonSerializerContext instead.");
    }

    private static T? As<T>(object? value) => value is null ? default : (T)value;

    private static FormatException Invalid(int fid, JsonElement value, string expected) =>
        new($"Field {fid} holds {value.GetRawText()}, which is not {expected}.");
}
