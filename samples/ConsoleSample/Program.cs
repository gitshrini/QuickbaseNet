using QuickbaseNet;

// dotnet run -- with QB_REALM, QB_TOKEN and QB_TABLE_ID set in the environment.
var realm = Require("QB_REALM");
var tableId = Require("QB_TABLE_ID");

var qb = new QuickbaseClient(new QuickbaseOptions
{
    Realm = realm,
    UserToken = Require("QB_TOKEN"),
    UserAgent = "QuickbaseNet.ConsoleSample/1.0",
});

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};

var fields = await qb.Fields.ListAsync(tableId, cts.Token);
Console.WriteLine($"{fields.Count} fields in {tableId}:");
foreach (var field in fields.Take(10))
{
    Console.WriteLine($"  {field.Id,4}  {field.Label} ({field.FieldType}{(field.IsReadOnly ? ", read-only" : "")})");
}

var columns = fields.Where(f => f.Id != 3).Take(3).Select(f => f.Id).Prepend(3).ToArray();
var page = await qb.Records.QueryAsync(
    new RecordQuery
    {
        From = tableId,
        Select = columns,
        SortBy = [Sort.Desc(2)],
        Options = new QueryOptions { Top = 5 },
    },
    cts.Token);

Console.WriteLine();
Console.WriteLine($"Latest {page.Records.Count} of {page.TotalRecords} records:");
foreach (var record in page.Records)
{
    Console.WriteLine("  " + string.Join(" | ", columns.Select(fid => $"{fid}={record.GetString(fid)}")));
}

var changedThisWeek = 0;
var lastWeek = Filter.Fid(2).OnOrAfter(DateTimeOffset.UtcNow.AddDays(-7));
await foreach (var _ in qb.Records.QueryAllAsync(new RecordQuery { From = tableId, Select = [3], Where = lastWeek }, cts.Token))
{
    changedThisWeek++;
}

Console.WriteLine();
Console.WriteLine($"{changedThisWeek} records changed in the last 7 days.");

static string Require(string name) =>
    Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
        ? value
        : throw new InvalidOperationException($"Set the {name} environment variable.");
