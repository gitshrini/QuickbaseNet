using System.Text.Json.Serialization;

namespace QuickbaseNet.Json;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    NumberHandling = JsonNumberHandling.AllowReadingFromString)]
[JsonSerializable(typeof(ErrorBody))]
[JsonSerializable(typeof(App))]
[JsonSerializable(typeof(Table))]
[JsonSerializable(typeof(Field))]
[JsonSerializable(typeof(Report))]
[JsonSerializable(typeof(List<Table>))]
[JsonSerializable(typeof(List<Field>))]
[JsonSerializable(typeof(List<Report>))]
[JsonSerializable(typeof(RecordQuery))]
[JsonSerializable(typeof(QueryResponse))]
[JsonSerializable(typeof(UpsertRequest))]
[JsonSerializable(typeof(UpsertResponse))]
[JsonSerializable(typeof(DeleteRequest))]
[JsonSerializable(typeof(DeleteResponse))]
[JsonSerializable(typeof(FileAttachment))]
[JsonSerializable(typeof(FileVersion))]
internal sealed partial class QuickbaseJsonContext : JsonSerializerContext;
