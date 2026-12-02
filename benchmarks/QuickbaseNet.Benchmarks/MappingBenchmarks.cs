using System.Globalization;
using System.Text;
using System.Text.Json;
using BenchmarkDotNet.Attributes;

namespace QuickbaseNet.Benchmarks;

[MemoryDiagnoser]
public class MappingBenchmarks
{
    private readonly RecordMapper<Invoice> _generated = ((IRecordMapped<Invoice>)new Invoice()).Mapper;

#pragma warning disable IL2026, IL3050
    private readonly RecordMapper<Invoice> _reflection = RecordMapper.Reflection<Invoice>();
#pragma warning restore IL2026, IL3050

    private Record[] _records = [];
    private Invoice[] _invoices = [];

    [Params(1_000)]
    public int Count { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var json = new StringBuilder("[");
        for (var i = 1; i <= Count; i++)
        {
            var disputed = i % 7 == 0 ? "true" : "false";
            json.Append(i > 1 ? "," : "").Append(CultureInfo.InvariantCulture, $$$"""
                {"3":{"value":{{{i}}}},"6":{"value":"INV-{{{i:D6}}}"},"7":{"value":"Customer {{{i % 50}}}"},"8":{"value":{{{i * 12.5m}}}},
                "9":{"value":"2025-0{{{(i % 9) + 1}}}-15"},"10":{"value":"2025-06-01T12:00:00Z"},"11":{"value":{{{disputed}}}},"12":{"value":"30"}}
                """);
        }

        // Records are parsed the same way the client parses query responses.
        var wrapped = "{\"data\":" + json.Append(']') + ",\"fields\":[],\"metadata\":{\"totalRecords\":" + Count + "}}";
        using var document = JsonDocument.Parse(wrapped);
        _records = [.. document.RootElement.GetProperty("data").EnumerateArray().Select(ToRecord)];
        _invoices = [.. _records.Select(_generated.Read)];
    }

    [Benchmark(Baseline = true)]
    public Invoice ReadGenerated()
    {
        Invoice last = null!;
        foreach (var record in _records)
        {
            last = _generated.Read(record);
        }

        return last;
    }

    [Benchmark]
    public Invoice ReadReflection()
    {
        Invoice last = null!;
        foreach (var record in _records)
        {
            last = _reflection.Read(record);
        }

        return last;
    }

    [Benchmark]
    public int WriteGenerated()
    {
        var total = 0;
        foreach (var invoice in _invoices)
        {
            var data = new RecordData();
            _generated.Write(invoice, data);
            total += data.Count;
        }

        return total;
    }

    [Benchmark]
    public int WriteReflection()
    {
        var total = 0;
        foreach (var invoice in _invoices)
        {
            var data = new RecordData();
            _reflection.Write(invoice, data);
            total += data.Count;
        }

        return total;
    }

    private static Record ToRecord(JsonElement row) =>
        new(row.EnumerateObject().Select(p => new KeyValuePair<int, JsonElement>(int.Parse(p.Name, CultureInfo.InvariantCulture), p.Value.GetProperty("value").Clone())));
}
