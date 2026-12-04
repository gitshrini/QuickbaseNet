using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace QuickbaseNet.AI;

[JsonSerializable(typeof(JsonObject))]
internal sealed partial class ToolJsonContext : JsonSerializerContext;
