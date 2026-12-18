using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace QuickbaseNet.Tests;

public sealed class FileTests
{
    private const string Attachment = """
        {"url":"/files/bqx7xre7m/12/8/2","versions":[
          {"versionNumber":1,"fileName":"quote-v1.pdf","uploaded":"2026-11-02T09:15:00Z","creator":{"id":"5612.abcd","name":"Dana Ruiz","email":"dana@example.com"}},
          {"versionNumber":2,"fileName":"quote-v2.pdf","uploaded":"2026-11-20T16:40:00Z","creator":{"id":"5612.abcd","name":"Dana Ruiz","email":"dana@example.com"}}
        ]}
        """;

    [Fact]
    public async Task Download_decodes_base64_and_reads_file_name()
    {
        var handler = new FakeHandler().Respond(HttpStatusCode.OK, "aGVsbG8gd29ybGQ=", WithFileName("\"notes.txt\""));
        var qb = TestClient.Create(handler);

        var file = await qb.Files.DownloadAsync("bqx7xre7m", 12, 8, 2, TestContext.Current.CancellationToken);

        Assert.Equal("notes.txt", file.FileName);
        Assert.Equal("hello world", Encoding.UTF8.GetString(file.Content));
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.quickbase.com/v1/files/bqx7xre7m/12/8/2", request.Uri.ToString());
        Assert.Equal("acme.quickbase.com", request.Headers["QB-Realm-Hostname"]);
    }

    [Fact]
    public async Task Download_prefers_encoded_file_name()
    {
        var handler = new FakeHandler().Respond(HttpStatusCode.OK, "", r =>
            r.Content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileName = "\"Angebot.pdf\"", FileNameStar = "Angebot für Kunde.pdf" });
        var qb = TestClient.Create(handler);

        var file = await qb.Files.DownloadAsync("t", 1, 8, 1, TestContext.Current.CancellationToken);

        Assert.Equal("Angebot für Kunde.pdf", file.FileName);
        Assert.Empty(file.Content);
    }

    [Fact]
    public async Task Download_without_content_disposition_has_null_name()
    {
        var handler = new FakeHandler().Respond(HttpStatusCode.OK, "AQID");
        var qb = TestClient.Create(handler);

        var file = await qb.Files.DownloadAsync("t", 1, 8, 1, TestContext.Current.CancellationToken);

        Assert.Null(file.FileName);
        Assert.Equal(new byte[] { 1, 2, 3 }, file.Content);
    }

    [Theory]
    [InlineData("\"aGVsbG8gd29ybGQ=\"")]
    [InlineData("aGVsbG8g\r\nd29ybGQ=\r\n")]
    [InlineData("  aGVs bG8g d29y bGQ=  ")]
    public async Task Download_tolerates_quotes_and_line_breaks(string body)
    {
        var handler = new FakeHandler().Respond(HttpStatusCode.OK, body);
        var qb = TestClient.Create(handler);

        var file = await qb.Files.DownloadAsync("t", 1, 8, 1, TestContext.Current.CancellationToken);

        Assert.Equal("hello world", Encoding.UTF8.GetString(file.Content));
    }

    [Fact]
    public async Task Download_to_stream_decodes_large_files_across_chunk_boundaries()
    {
        var content = new byte[300_001];
        new Random(42).NextBytes(content);

        // Line breaks every 76 characters, as MIME encoders write them, so groups of four straddle reads.
        var encoded = Convert.ToBase64String(content, Base64FormattingOptions.InsertLineBreaks);
        var handler = new FakeHandler().Respond(HttpStatusCode.OK, encoded, WithFileName("scan.tif"));
        var qb = TestClient.Create(handler);

        using var destination = new MemoryStream();
        var name = await qb.Files.DownloadToAsync("t", 1, 8, 1, destination, TestContext.Current.CancellationToken);

        Assert.Equal("scan.tif", name);
        Assert.Equal(content, destination.ToArray());
    }

    [Fact]
    public async Task Download_rejects_truncated_base64()
    {
        var handler = new FakeHandler().Respond(HttpStatusCode.OK, "aGVsbG8");
        var qb = TestClient.Create(handler);

        await Assert.ThrowsAsync<FormatException>(() => qb.Files.DownloadAsync("t", 1, 8, 1, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Download_maps_errors()
    {
        var handler = new FakeHandler().Respond(
            HttpStatusCode.NotFound,
            """{"message":"Not Found","description":"File version 9 does not exist."}""");
        var qb = TestClient.Create(handler);

        var ex = await Assert.ThrowsAsync<QuickbaseException>(() => qb.Files.DownloadAsync("t", 1, 8, 9, TestContext.Current.CancellationToken));

        Assert.Equal(HttpStatusCode.NotFound, ex.StatusCode);
        Assert.Equal("File version 9 does not exist.", ex.Description);
    }

    [Theory]
    [InlineData(0, 8, 1)]
    [InlineData(1, 0, 1)]
    [InlineData(1, 8, 0)]
    public async Task Download_validates_ids_before_sending(long recordId, int fieldId, int versionNumber)
    {
        var handler = new FakeHandler();
        var qb = TestClient.Create(handler);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => qb.Files.DownloadAsync("t", recordId, fieldId, versionNumber, TestContext.Current.CancellationToken));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Upload_merges_on_record_id_and_returns_the_attachment()
    {
        var handler = new FakeHandler().RespondJson($$$"""
            {"data":[{"3":{"value":12},"8":{"value":{{{Attachment}}}}}],
             "metadata":{"createdRecordIds":[],"updatedRecordIds":[12],"unchangedRecordIds":[],"totalNumberOfRecordsProcessed":1}}
            """);
        var qb = TestClient.Create(handler);

        var attachment = await qb.Files.UploadAsync("bqx7xre7m", 12, 8, "quote-v2.pdf", Encoding.UTF8.GetBytes("hello"), TestContext.Current.CancellationToken);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.quickbase.com/v1/records", request.Uri.ToString());
        Assert.Equal(
            """{"to":"bqx7xre7m","data":[{"3":{"value":12},"8":{"value":{"fileName":"quote-v2.pdf","data":"aGVsbG8="}}}],"mergeFieldId":3,"fieldsToReturn":[8]}""",
            request.Body);
        Assert.NotNull(attachment);
        Assert.Equal(2, attachment.Latest!.VersionNumber);
    }

    [Fact]
    public async Task Upload_from_stream_sends_the_same_body()
    {
        var handler = new FakeHandler().RespondJson("""{"data":[],"metadata":{"createdRecordIds":[],"updatedRecordIds":[12],"unchangedRecordIds":[],"totalNumberOfRecordsProcessed":1}}""");
        var qb = TestClient.Create(handler);

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("hello"));
        var attachment = await qb.Files.UploadAsync("t", 12, 8, "a.txt", stream, TestContext.Current.CancellationToken);

        Assert.Null(attachment);
        Assert.Contains("""{"fileName":"a.txt","data":"aGVsbG8="}""", handler.Requests[0].Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Upload_to_missing_record_throws_with_the_line_error()
    {
        var handler = new FakeHandler().RespondJson("""
            {"data":[],"metadata":{"createdRecordIds":[],"updatedRecordIds":[],"unchangedRecordIds":[],"totalNumberOfRecordsProcessed":0,
             "lineErrors":{"1":["No record with key field value 99 exists."]}}}
            """);
        var qb = TestClient.Create(handler);

        var ex = await Assert.ThrowsAsync<QuickbaseException>(() => qb.Files.UploadAsync("t", 99, 8, "a.txt", [1], TestContext.Current.CancellationToken));

        Assert.Contains("No record with key field value 99 exists.", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task File_values_can_be_written_in_any_upsert()
    {
        var handler = new FakeHandler().RespondJson("""{"data":[],"metadata":{"createdRecordIds":[1],"updatedRecordIds":[],"unchangedRecordIds":[],"totalNumberOfRecordsProcessed":1}}""");
        var qb = TestClient.Create(handler);

        await qb.Records.UpsertAsync(
            "t",
            [new RecordData { [6] = "Depot roof", [8] = FieldValue.File("plan.pdf", [0xFF, 0xFE]) }],
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(
            """{"to":"t","data":[{"6":{"value":"Depot roof"},"8":{"value":{"fileName":"plan.pdf","data":"//4="}}}]}""",
            handler.Requests[0].Body);
    }

    [Fact]
    public async Task Delete_version_returns_what_was_deleted()
    {
        var handler = new FakeHandler().RespondJson("""
            {"versionNumber":1,"fileName":"quote-v1.pdf","uploaded":"2026-11-02T09:15:00Z","creator":{"id":"5612.abcd","name":"Dana Ruiz","email":"dana@example.com","userName":"druiz"}}
            """);
        var qb = TestClient.Create(handler);

        var deleted = await qb.Files.DeleteVersionAsync("bqx7xre7m", 12, 8, 1, TestContext.Current.CancellationToken);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Delete, request.Method);
        Assert.Equal("https://api.quickbase.com/v1/files/bqx7xre7m/12/8/1", request.Uri.ToString());
        Assert.Equal(1, deleted.VersionNumber);
        Assert.Equal("quote-v1.pdf", deleted.FileName);
        Assert.Equal(new DateTimeOffset(2026, 11, 2, 9, 15, 0, TimeSpan.Zero), deleted.Uploaded);
        Assert.Equal("druiz", deleted.Creator!.UserName);
    }

    [Fact]
    public void Record_reads_file_attachment_metadata()
    {
        var record = new Record([new KeyValuePair<int, JsonElement>(8, JsonDocument.Parse(Attachment).RootElement)]);

        var file = record.GetFile(8);

        Assert.NotNull(file);
        Assert.Equal("/files/bqx7xre7m/12/8/2", file.Url);
        Assert.Equal(2, file.Versions.Count);
        Assert.Equal("quote-v2.pdf", file.Latest!.FileName);
        Assert.Equal("Dana Ruiz", file.Latest.Creator!.Name);
        Assert.Equal(file.Latest.VersionNumber, record.Get<FileAttachment>(8)!.Latest!.VersionNumber);
    }

    [Theory]
    [InlineData("""{"url":"","versions":[]}""")]
    [InlineData("\"\"")]
    [InlineData("null")]
    public void Record_returns_null_for_empty_attachment(string json)
    {
        var record = new Record([new KeyValuePair<int, JsonElement>(8, JsonDocument.Parse(json).RootElement)]);

        Assert.Null(record.GetFile(8));
        Assert.Null(record.GetFile(9));
    }

    [Fact]
    public void Record_rejects_non_attachment_values()
    {
        var record = new Record([new KeyValuePair<int, JsonElement>(8, JsonDocument.Parse("42").RootElement)]);

        Assert.Throws<FormatException>(() => record.GetFile(8));
    }

    private static Action<HttpResponseMessage> WithFileName(string name) =>
        response => response.Content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileName = name };
}
