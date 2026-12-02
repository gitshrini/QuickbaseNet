using System.Text.Json;

namespace QuickbaseNet.Tests;

public sealed class DeleteTests
{
    [Fact]
    public async Task Sends_delete_with_where_and_returns_count()
    {
        var handler = new FakeHandler().RespondJson("""{"numberDeleted":4}""");
        var qb = TestClient.Create(handler);

        var deleted = await qb.Records.DeleteAsync("bqx7xre7m", Filter.Fid(7).Is("Closed"), TestContext.Current.CancellationToken);

        Assert.Equal(4, deleted);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Delete, request.Method);
        using var body = JsonDocument.Parse(request.Body!);
        Assert.Equal("bqx7xre7m", body.RootElement.GetProperty("from").GetString());
        Assert.Equal("{7.EX.'Closed'}", body.RootElement.GetProperty("where").GetString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task Refuses_empty_where(string? where)
    {
        var handler = new FakeHandler();
        var qb = TestClient.Create(handler);

        await Assert.ThrowsAsync<ArgumentException>(() => qb.Records.DeleteAsync("t", where!, TestContext.Current.CancellationToken));
        Assert.Empty(handler.Requests);
    }
}
