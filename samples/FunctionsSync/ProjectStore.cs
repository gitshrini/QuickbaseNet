using Microsoft.Data.SqlClient;

namespace FunctionsSync;

/// <summary>Writes synced projects and the sync watermark to Azure SQL.</summary>
public sealed class ProjectStore(string connectionString)
{
    private const string Merge = """
        MERGE dbo.Projects WITH (HOLDLOCK) AS target
        USING (SELECT @Rid AS Rid) AS source ON target.Rid = source.Rid
        WHEN MATCHED THEN
            UPDATE SET Name = @Name, Status = @Status, Budget = @Budget, Due = @Due, Modified = @Modified
        WHEN NOT MATCHED THEN
            INSERT (Rid, Name, Status, Budget, Due, Modified) VALUES (@Rid, @Name, @Status, @Budget, @Due, @Modified);
        """;

    public async Task<DateTimeOffset> GetWatermarkAsync(string tableId, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand("SELECT LastModified FROM dbo.SyncState WHERE TableId = @TableId", connection);
        command.Parameters.AddWithValue("@TableId", tableId);
        return await command.ExecuteScalarAsync(cancellationToken) is DateTimeOffset value ? value : DateTimeOffset.UnixEpoch;
    }

    public async Task SaveAsync(string tableId, IReadOnlyList<Project> projects, DateTimeOffset watermark, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);

        await using (var merge = new SqlCommand(Merge, connection, transaction))
        {
            var rid = merge.Parameters.Add("@Rid", System.Data.SqlDbType.BigInt);
            var name = merge.Parameters.Add("@Name", System.Data.SqlDbType.NVarChar, 400);
            var status = merge.Parameters.Add("@Status", System.Data.SqlDbType.NVarChar, 100);
            var budget = merge.Parameters.Add("@Budget", System.Data.SqlDbType.Decimal);
            budget.Precision = 18;
            budget.Scale = 2;
            var due = merge.Parameters.Add("@Due", System.Data.SqlDbType.Date);
            var modified = merge.Parameters.Add("@Modified", System.Data.SqlDbType.DateTimeOffset);

            foreach (var project in projects)
            {
                rid.Value = project.Rid;
                name.Value = (object?)project.Name ?? DBNull.Value;
                status.Value = (object?)project.Status ?? DBNull.Value;
                budget.Value = (object?)project.Budget ?? DBNull.Value;
                due.Value = project.Due is { } d ? d.ToDateTime(TimeOnly.MinValue) : DBNull.Value;
                modified.Value = project.Modified;
                await merge.ExecuteNonQueryAsync(cancellationToken);
            }
        }

        // Watermark and rows commit together, so a crash never skips records on the next run.
        await using (var state = new SqlCommand(
            """
            UPDATE dbo.SyncState SET LastModified = @LastModified WHERE TableId = @TableId;
            IF @@ROWCOUNT = 0 INSERT dbo.SyncState (TableId, LastModified) VALUES (@TableId, @LastModified);
            """,
            connection,
            transaction))
        {
            state.Parameters.AddWithValue("@TableId", tableId);
            state.Parameters.AddWithValue("@LastModified", watermark);
            await state.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }
}
