using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.AI;

namespace QuickbaseNet.AI;

/// <summary>Reads tool arguments whether they arrive as parsed JSON from a model or as CLR values from code.</summary>
internal readonly struct ToolArguments(AIFunctionArguments arguments)
{
    public string RequiredString(string name) => OptionalString(name) ?? throw new ToolException($"{name} is required.");

    public string? OptionalString(string name)
    {
        var text = Get(name) switch
        {
            null => null,
            JsonElement { ValueKind: JsonValueKind.String } json => json.GetString(),
            JsonElement { ValueKind: JsonValueKind.Number } json => json.GetRawText(),
            JsonElement { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } => null,
            JsonElement json => throw new ToolException($"{name} must be a string, not {Describe(json.ValueKind)}."),
            string value => value,
            IFormattable value => value.ToString(null, CultureInfo.InvariantCulture),
            var value => value.ToString(),
        };

        return string.IsNullOrWhiteSpace(text) ? null : text!.Trim();
    }

    public int? OptionalInt(string name) => Get(name) switch
    {
        null => null,
        JsonElement { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } => null,
        JsonElement json when json.ValueKind == JsonValueKind.Number && json.TryGetInt32(out var number) => number,
        JsonElement json when json.ValueKind == JsonValueKind.String && TryParse(json.GetString(), out var number) => number,
        int number => number,
        long number when number is >= int.MinValue and <= int.MaxValue => (int)number,
        string text when TryParse(text, out var number) => number,
        _ => throw new ToolException($"{name} must be a whole number."),
    };

    public IReadOnlyList<int>? OptionalInts(string name)
    {
        switch (Get(name))
        {
            case null:
                return null;
            case IEnumerable<int> numbers:
                return [.. numbers];
        }

        if (OptionalJson(name) is not { } json)
        {
            return null;
        }

        if (json.ValueKind != JsonValueKind.Array)
        {
            throw new ToolException($"{name} must be an array of field IDs.");
        }

        var result = new List<int>(json.GetArrayLength());
        foreach (var item in json.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out var number))
            {
                result.Add(number);
            }
            else if (item.ValueKind == JsonValueKind.String && TryParse(item.GetString(), out number))
            {
                result.Add(number);
            }
            else
            {
                throw new ToolException($"{name} must be an array of field IDs. {item.GetRawText()} is not one.");
            }
        }

        return result.Count == 0 ? null : result;
    }

    /// <summary>
    /// Returns an argument as JSON. Some models send arrays and objects as a JSON string, so a string that parses is accepted.
    /// </summary>
    public JsonElement? OptionalJson(string name)
    {
        var value = Get(name);
        if (value is JsonElement { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined })
        {
            return null;
        }

        if (value is JsonElement { ValueKind: not JsonValueKind.String } element)
        {
            return element;
        }

        var text = value switch
        {
            null => null,
            JsonElement json => json.GetString(),
            string s => s,
            _ => throw new ToolException($"{name} must be JSON."),
        };

        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(text!);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            throw new ToolException($"{name} is not valid JSON.");
        }
    }

    private object? Get(string name) => arguments.TryGetValue(name, out var value) ? value : null;

    private static bool TryParse(string? text, out int number) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out number);

    private static string Describe(JsonValueKind kind) => kind switch
    {
        JsonValueKind.Object => "an object",
        JsonValueKind.Array => "an array",
        _ => "a " + kind.ToString().ToLowerInvariant(),
    };
}
