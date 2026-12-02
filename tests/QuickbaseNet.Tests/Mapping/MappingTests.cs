using System.Text.Json;
using QuickbaseNet.Json;

namespace QuickbaseNet.Tests.Mapping;

public sealed class MappingTests
{
    private const string FullRecord = """
        {
          "3": {"value": 42},
          "6": {"value": "Bridge retrofit"},
          "7": {"value": "125000.50"},
          "8": {"value": "2025-09-30"},
          "9": {"value": true},
          "10": {"value": 2},
          "11": {"value": 0.75},
          "12": {"value": "2025-03-01T15:00:00Z"},
          "13": {"value": "2025-04-02T08:15:30Z"},
          "14": {"value": ["civil", "priority"]},
          "15": {"value": {"email": "jo@example.com", "name": "Jo"}},
          "2": {"value": "2025-05-05T10:00:00Z"},
          "20": {"value": 99.5}
        }
        """;

    private const string SparseRecord = """{"3": {"value": 7}, "6": {"value": ""}, "7": {"value": null}}""";

    private static readonly RecordMapper<Project> s_generated = ((IRecordMapped<Project>)new Project()).Mapper;

#pragma warning disable IL2026, IL3050
    private static readonly RecordMapper<Project> s_reflection = RecordMapper.Reflection<Project>();
#pragma warning restore IL2026, IL3050

    [Fact]
    public void Generated_mapper_reads_every_supported_type()
    {
        var project = s_generated.Read(Parse(FullRecord));

        Assert.Equal(42, project.Rid);
        Assert.Equal("Bridge retrofit", project.Name);
        Assert.Equal(125000.50m, project.Budget);
        Assert.Equal(new DateOnly(2025, 9, 30), project.Due);
        Assert.True(project.Active);
        Assert.Equal(2, project.Priority);
        Assert.Equal(0.75, project.Score);
        Assert.Equal(new DateTimeOffset(2025, 3, 1, 15, 0, 0, TimeSpan.Zero), project.Kickoff);
        Assert.Equal(new DateTime(2025, 4, 2, 8, 15, 30, DateTimeKind.Utc), project.Reviewed);
        Assert.Equal(["civil", "priority"], project.Tags!);
        Assert.Equal("Jo", project.Owner.GetProperty("name").GetString());
        Assert.Equal(99.5m, project.Total);
        Assert.Null(project.NotMapped);
    }

    [Theory]
    [InlineData(FullRecord)]
    [InlineData(SparseRecord)]
    public void Generated_and_reflection_reads_match(string json)
    {
        var record = Parse(json);

        var generated = s_generated.Read(record);
        var reflected = s_reflection.Read(record);

        Assert.Equal(Snapshot(generated), Snapshot(reflected));
    }

    [Fact]
    public void Generated_and_reflection_writes_match()
    {
        var project = s_generated.Read(Parse(FullRecord));
        var generated = new RecordData();
        var reflected = new RecordData();

        s_generated.Write(project, generated);
        s_reflection.Write(project, reflected);

        Assert.Equal(Serialize(generated), Serialize(reflected));
        Assert.False(generated.Contains(2));
        Assert.False(generated.Contains(20));
        Assert.Equal("2025-09-30", generated[8].ToString());
    }

    [Fact]
    public void Fids_are_sorted_and_include_read_only_fields()
    {
        Assert.Equal([2, 3, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 20], s_generated.Fids);
        Assert.Equal(s_generated.Fids, s_reflection.Fids);
    }

    [Fact]
    public void Records_with_init_and_structs_are_supported()
    {
        var record = Parse("""{"3":{"value":5},"6":{"value":"Design"},"7":{"value":"3.5"}}""");

        var milestone = ((IRecordMapped<Milestone>)new Milestone()).Mapper.Read(record);
        var hours = default(Hours) is IRecordMapped<Hours> mapped ? mapped.Mapper.Read(record) : default;

        Assert.Equal(new Milestone { Rid = 5, Title = "Design" }, milestone);
        Assert.Equal(3.5m, hours.Logged);
        Assert.IsAssignableFrom<IRecordMapped<Outer.Nested>>(new Outer.Nested());
    }

    [Fact]
    public void Reflection_handles_types_the_generator_skips()
    {
#pragma warning disable IL2026, IL3050
        var mapper = RecordMapper.Reflection<PlainProject>();
#pragma warning restore IL2026, IL3050

        var item = mapper.Read(Parse("""{"3":{"value":9},"6":{"value":"Plain"},"7":{"value":"https://example.com/p/9"}}"""));

        Assert.Equal(9, item.Rid);
        Assert.Equal(new Uri("https://example.com/p/9"), item.Link);
        Assert.Empty(typeof(PlainProject).GetInterfaces());
    }

    [Fact]
    public async Task Typed_query_selects_mapped_fids()
    {
        var handler = new FakeHandler().RespondJson("""{"data":[""" + FullRecord + """],"fields":[],"metadata":{"totalRecords":1,"numRecords":1,"skip":0}}""");
        var qb = TestClient.Create(handler);

        var page = await qb.Records.QueryAsync<Project>(new RecordQuery { From = "t" }, TestContext.Current.CancellationToken);

        Assert.Equal("Bridge retrofit", Assert.Single(page.Records).Name);
        var select = JsonDocument.Parse(handler.Requests[0].Body!).RootElement.GetProperty("select");
        Assert.Equal(s_generated.Fids, select.EnumerateArray().Select(e => e.GetInt32()));
    }

    [Fact]
    public async Task Typed_query_all_maps_every_page()
    {
        var handler = new FakeHandler()
            .RespondJson(Responses.Page(1, 2, 3, 0))
            .RespondJson(Responses.Page(3, 1, 3, 2));
        var qb = TestClient.Create(handler);

        var items = await PagingTests.ToListAsync(qb.Records.QueryAllAsync<Milestone>(new RecordQuery { From = "t" }, TestContext.Current.CancellationToken));

        Assert.Equal(["Row 1", "Row 2", "Row 3"], items.Select(m => m.Title));
    }

    [Fact]
    public async Task Typed_upsert_skips_read_only_and_new_record_ids()
    {
        var handler = new FakeHandler().RespondJson("""{"data":[],"metadata":{"createdRecordIds":[1],"updatedRecordIds":[],"unchangedRecordIds":[],"totalNumberOfRecordsProcessed":1}}""");
        var qb = TestClient.Create(handler);
        var milestone = new Milestone { Title = "Kickoff" };

        await qb.Records.UpsertAsync("t", [milestone], new UpsertOptions { MergeFieldId = 6 }, TestContext.Current.CancellationToken);

        var data = JsonDocument.Parse(handler.Requests[0].Body!).RootElement.GetProperty("data")[0];
        Assert.Equal("""{"6":{"value":"Kickoff"}}""", data.GetRawText());
    }

    private static Record Parse(string json) => JsonSerializer.Deserialize(json, QuickbaseJsonContext.Default.Record)!;

    private static string Serialize(RecordData data) => JsonSerializer.Serialize(data, QuickbaseJsonContext.Default.RecordData);

    private static string Snapshot(Project p) =>
        string.Join("|", p.Rid, p.Name, p.Budget, p.Due, p.Active, p.Priority, p.Score, p.Kickoff, p.Reviewed.ToString("O"), p.Reviewed.Kind,
            p.Tags is null ? "null" : string.Join(",", p.Tags), p.Owner.ValueKind == JsonValueKind.Undefined ? "undefined" : p.Owner.GetRawText(), p.Modified, p.Total);
}
