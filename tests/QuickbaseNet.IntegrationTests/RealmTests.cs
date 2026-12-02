namespace QuickbaseNet.IntegrationTests;

public sealed class RealmTests
{
    [Fact]
    public async Task Lists_fields_of_the_table()
    {
        var qb = LiveRealm.Connect();

        var fields = await qb.Fields.ListAsync(LiveRealm.TableId, TestContext.Current.CancellationToken);

        Assert.Contains(fields, f => f.Id == 3);
    }

    [Fact]
    public async Task Queries_a_page_with_record_ids()
    {
        var qb = LiveRealm.Connect();

        var page = await qb.Records.QueryAsync(
            new RecordQuery { From = LiveRealm.TableId, Select = [3], SortBy = [Sort.Asc(3)], Options = new QueryOptions { Top = 5 } },
            TestContext.Current.CancellationToken);

        Assert.True(page.Records.Count <= 5);
        Assert.All(page.Records, r => Assert.NotNull(r.Rid));
    }

    [Fact]
    public async Task Paging_returns_each_record_once()
    {
        var qb = LiveRealm.Connect();
        var query = new RecordQuery { From = LiveRealm.TableId, Select = [3], SortBy = [Sort.Asc(3)], Options = new QueryOptions { Top = 25 } };

        var rids = new List<long>();
        await foreach (var record in qb.Records.QueryAllAsync(query, TestContext.Current.CancellationToken))
        {
            rids.Add(record.Rid!.Value);
            if (rids.Count == 200)
            {
                break;
            }
        }

        Assert.Equal(rids.Count, rids.Distinct().Count());
        Assert.Equal(rids.Order(), rids);
    }

    [Fact]
    public async Task Bad_filter_maps_to_quickbase_exception()
    {
        var qb = LiveRealm.Connect();

        var ex = await Assert.ThrowsAsync<QuickbaseException>(() => qb.Records.QueryAsync(
            new RecordQuery { From = LiveRealm.TableId, Where = "{999999.EX.'x'}" },
            TestContext.Current.CancellationToken));

        Assert.NotNull(ex.StatusCode);
        Assert.NotNull(ex.QuickbaseMessage);
    }

    [Fact]
    public async Task Creates_and_deletes_a_record()
    {
        var qb = LiveRealm.Connect();
        Assert.SkipUnless(LiveRealm.AllowWrites, "Set QB_ALLOW_WRITES=1 to run tests that change data.");

        var result = await qb.Records.UpsertAsync(LiveRealm.TableId, [new RecordData()], new UpsertOptions { FieldsToReturn = [3] }, TestContext.Current.CancellationToken);
        var rid = Assert.Single(result.CreatedRecordIds);

        var deleted = await qb.Records.DeleteAsync(LiveRealm.TableId, Filter.Fid(3).Is(rid), TestContext.Current.CancellationToken);

        Assert.Equal(1, deleted);
    }
}
