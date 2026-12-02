using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace QuickbaseNet.Json;

// Records arrive as {"6": {"value": "Acme"}, "7": {"value": 12}}. The wrapper object is dropped here
// so callers only ever see the value.
internal sealed class RecordJsonConverter : JsonConverter<Record>
{
    public override Record Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("Expected a record object.");
        }

        var values = new Dictionary<int, JsonElement>();
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var name = reader.GetString();
            if (!int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var fid))
            {
                throw new JsonException($"Record key '{name}' is not a field ID.");
            }

            reader.Read();
            values[fid] = ReadCell(ref reader);
        }

        return new Record(values);
    }

    public override void Write(Utf8JsonWriter writer, Record value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        foreach (var field in value)
        {
            writer.WritePropertyName(field.Key.ToString(CultureInfo.InvariantCulture));
            writer.WriteStartObject();
            writer.WritePropertyName("value");
            field.Value.WriteTo(writer);
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    }

    private static JsonElement ReadCell(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            return JsonElement.ParseValue(ref reader);
        }

        JsonElement value = default;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var isValue = reader.ValueTextEquals("value"u8);
            reader.Read();
            if (isValue)
            {
                value = JsonElement.ParseValue(ref reader);
            }
            else
            {
                reader.Skip();
            }
        }

        return value;
    }
}
