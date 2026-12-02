using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace QuickbaseNet.Json;

internal sealed class RecordDataJsonConverter : JsonConverter<RecordData>
{
    public override RecordData Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var data = new RecordData();
        foreach (var field in new RecordJsonConverter().Read(ref reader, typeof(Record), options))
        {
            data[field.Key] = field.Value;
        }

        return data;
    }

    public override void Write(Utf8JsonWriter writer, RecordData value, JsonSerializerOptions options)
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
}
