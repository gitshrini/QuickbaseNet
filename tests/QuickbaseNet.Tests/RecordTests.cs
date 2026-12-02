using System.Text.Json;
using QuickbaseNet.Json;

namespace QuickbaseNet.Tests;

public sealed class RecordTests
{
    private static Record Parse(string json) => JsonSerializer.Deserialize(json, QuickbaseJsonContext.Default.Record)!;

    [Fact]
    public void Unwraps_value_objects()
    {
        var record = Parse("""{"3":{"value":42},"6":{"value":"Acme"},"7":{"value":1250.5}}""");

        Assert.Equal(42, record.Rid);
        Assert.Equal("Acme", record.GetString(6));
        Assert.Equal(1250.5m, record.GetDecimal(7));
        Assert.Equal(3, record.Count);
        Assert.Equal(JsonValueKind.String, record[6].ValueKind);
    }

    [Fact]
    public void Numbers_sent_as_strings_still_parse()
    {
        var record = Parse("""{"3":{"value":"17"},"7":{"value":"1,250.75"},"8":{"value":"12.0"}}""");

        Assert.Equal(17, record.Rid);
        Assert.Equal(1250.75m, record.GetDecimal(7));
        Assert.Equal(12, record.GetInt64(8));
        Assert.Equal(12, record.Get<int>(8));
    }

    [Fact]
    public void Missing_and_empty_fields_read_as_null()
    {
        var record = Parse("""{"6":{"value":""},"7":{"value":null}}""");

        Assert.Null(record.Rid);
        Assert.Equal("", record.GetString(6));
        Assert.Null(record.GetDecimal(6));
        Assert.Null(record.GetDecimal(7));
        Assert.Null(record.GetDate(7));
        Assert.Null(record.GetString(99));
        Assert.Equal(0m, record.Get<decimal>(7));
        Assert.Null(record.Get<decimal?>(7));
    }

    [Fact]
    public void Reads_checkboxes_in_every_shape()
    {
        var record = Parse("""{"10":{"value":true},"11":{"value":false},"12":{"value":"1"},"13":{"value":"false"},"14":{"value":1}}""");

        Assert.True(record.GetBoolean(10));
        Assert.False(record.GetBoolean(11));
        Assert.True(record.GetBoolean(12));
        Assert.False(record.GetBoolean(13));
        Assert.True(record.GetBoolean(14));
    }

    [Fact]
    public void Reads_dates_and_timestamps()
    {
        var record = Parse("""{"8":{"value":"2025-03-14"},"9":{"value":"2025-03-14T17:45:10Z"},"10":{"value":1741974310000}}""");

        Assert.Equal(new DateTime(2025, 3, 14), record.GetDate(8));
        Assert.Equal(new DateTimeOffset(2025, 3, 14, 17, 45, 10, TimeSpan.Zero), record.GetDateTime(9));
        Assert.Equal(new DateTimeOffset(2025, 3, 14, 17, 45, 10, TimeSpan.Zero), record.GetDateTime(10));
#if !QB_NETSTANDARD
        Assert.Equal(new DateOnly(2025, 3, 14), record.Get<DateOnly>(8));
#endif
        Assert.Equal(DateTimeKind.Utc, record.Get<DateTime>(9).Kind);
    }

    [Fact]
    public void Reads_multi_select_and_user_fields()
    {
        var record = Parse("""{"15":{"value":["Red","Blue"]},"16":{"value":{"email":"jo@example.com","id":"5.abc","name":"Jo"}}}""");

        Assert.Equal(["Red", "Blue"], record.Get<string[]>(15)!);
        Assert.Equal("Jo", record.Get<JsonElement>(16).GetProperty("name").GetString());
        Assert.StartsWith("{", record.GetString(16), StringComparison.Ordinal);
    }

    [Fact]
    public void Bad_values_name_the_field()
    {
        var record = Parse("""{"7":{"value":"n/a"}}""");

        var ex = Assert.Throws<FormatException>(() => record.GetDecimal(7));
        Assert.Contains("Field 7", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Unsupported_type_points_to_json_type_info()
    {
        var record = Parse("""{"7":{"value":1}}""");

        Assert.Throws<NotSupportedException>(() => record.Get<Uri>(7));
    }

    [Fact]
    public void Getters_ignore_current_culture()
    {
        using var _ = new CultureScope("de-DE");
        var record = Parse("""{"7":{"value":"1250.75"}}""");

        Assert.Equal(1250.75m, record.GetDecimal(7));
    }
}
