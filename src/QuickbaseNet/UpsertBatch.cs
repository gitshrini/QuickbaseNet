using System.Net.Http.Headers;
using System.Text.Json;
using QuickbaseNet.Json;

namespace QuickbaseNet;

// One upsert request under construction. Rows are serialized once, when they are added, so the batch knows its
// exact size before it is sent and the body is assembled from those bytes without serializing again.
internal sealed class UpsertBatch
{
    // Room for {"to":...,"data":[],"mergeFieldId":...,"fieldsToReturn":[...]} around the rows.
    private const int EnvelopeBytes = 1024;

    private static readonly MediaTypeHeaderValue s_json = new("application/json") { CharSet = "utf-8" };

    private readonly List<byte[]> _json = [];
    private long _bytes;

    public UpsertBatch(string tableId, UpsertOptions options)
    {
        TableId = tableId;
        Options = options;
        _bytes = EnvelopeBytes + (options.FieldsToReturn?.Count ?? 0) * 12L;
    }

    public string TableId { get; }

    public UpsertOptions Options { get; }

    public List<RecordData> Rows { get; } = [];

    public int Count => Rows.Count;

    // A comma separates each row from the one before it.
    public bool Fits(byte[] json) => _bytes + json.Length + (Count > 0 ? 1 : 0) <= Options.MaxRequestBytes;

    public void Add(RecordData row, byte[] json)
    {
        _bytes += json.Length + (Count > 0 ? 1 : 0);
        Rows.Add(row);
        _json.Add(json);
    }

    public HttpContent ToContent()
    {
        using var buffer = new MemoryStream((int)Math.Min(_bytes, int.MaxValue));
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("to", TableId);
            writer.WriteStartArray("data");
            foreach (var row in _json)
            {
                writer.WriteRawValue(row, skipInputValidation: true);
            }

            writer.WriteEndArray();
            if (Options.MergeFieldId is { } merge)
            {
                writer.WriteNumber("mergeFieldId", merge);
            }

            if (Options.FieldsToReturn is { } fields)
            {
                writer.WriteStartArray("fieldsToReturn");
                foreach (var fid in fields)
                {
                    writer.WriteNumberValue(fid);
                }

                writer.WriteEndArray();
            }

            writer.WriteEndObject();
        }

        var content = new ByteArrayContent(buffer.GetBuffer(), 0, (int)buffer.Length);
        content.Headers.ContentType = s_json;
        return content;
    }
}

// Serializes rows one at a time with a reused buffer.
internal sealed class RowSerializer : IDisposable
{
    private static readonly RecordDataJsonConverter s_converter = new();

    private readonly MemoryStream _buffer = new();
    private readonly Utf8JsonWriter _writer;

    public RowSerializer() => _writer = new Utf8JsonWriter(_buffer);

    public byte[] Serialize(RecordData row)
    {
        _buffer.SetLength(0);
        _writer.Reset(_buffer);
        s_converter.Write(_writer, row, QuickbaseJsonContext.Default.Options);
        _writer.Flush();
        return _buffer.ToArray();
    }

    public void Dispose()
    {
        _writer.Dispose();
        _buffer.Dispose();
    }
}
