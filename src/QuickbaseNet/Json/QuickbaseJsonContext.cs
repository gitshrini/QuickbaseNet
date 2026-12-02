using System.Text.Json.Serialization;

namespace QuickbaseNet.Json;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    NumberHandling = JsonNumberHandling.AllowReadingFromString)]
[JsonSerializable(typeof(ErrorBody))]
[JsonSerializable(typeof(App))]
[JsonSerializable(typeof(RecordQuery))]
[JsonSerializable(typeof(QueryResponse))]
internal sealed partial class QuickbaseJsonContext : JsonSerializerContext;
