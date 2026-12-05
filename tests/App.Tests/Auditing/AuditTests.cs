using App.Tests.Infrastructure;
using Npgsql;

namespace App.Tests.Auditing;

public sealed class AuditTests(PostgresFixture db)
{
    /// <summary>SR-17: each business operation leaves an audit row with who, what, which target, when (UTC) and correlation ID.</summary>
    [Fact]
    public async Task Operation_writes_audit_record_with_acting_user()
    {
        await using var factory = new AppFactory(db.Settings());
        using var user = await TestUsers.SignUpAsync(factory);
        var before = DateTimeOffset.UtcNow.AddSeconds(-5);

        var from = await user.OpenAccountAsync(50m, "from");
        var to = await user.OpenAccountAsync(0m, "to");
        using var transfer = await user.TransferAsync(from.Id, to.Id, 20m, "audit-" + Guid.NewGuid().ToString("N"));
        var transferId = (await System.Net.Http.Json.HttpContentJsonExtensions.ReadFromJsonAsync<TransferDto>(transfer.Content, TestContext.Current.CancellationToken))!.Id;

        var rows = (await ReadAuditAsync(user.UserId)).Where(r => !r.Action.StartsWith("user.", StringComparison.Ordinal)).ToList();

        Assert.Equal(3, rows.Count);
        Assert.Contains(rows, r => r.Action == "account.opened" && r.EntityType == "Account" && r.EntityId == from.Id.ToString());
        Assert.Contains(rows, r => r.Action == "account.opened" && r.EntityId == to.Id.ToString());
        Assert.Contains(rows, r => r.Action == "transfer.executed" && r.EntityType == "Transfer" && r.EntityId == transferId.ToString());
        foreach (var row in rows)
        {
            Assert.Equal(user.UserId, row.ActorUserId);
            Assert.InRange(row.OccurredAt, before, DateTimeOffset.UtcNow.AddSeconds(5));
            Assert.Equal(TimeSpan.Zero, row.OccurredAt.Offset);
            Assert.False(string.IsNullOrWhiteSpace(row.CorrelationId));
        }
    }

    /// <summary>Registration and each successful sign-in leave an audit row naming the user.</summary>
    [Fact]
    public async Task Registration_and_sign_in_write_audit_records()
    {
        await using var factory = new AppFactory(db.Settings());
        using var user = await TestUsers.SignUpAsync(factory);
        await TestUsers.LoginAsync(user.Http, user.Email, user.Password);

        var rows = await ReadAuditAsync(user.UserId);

        Assert.Single(rows, r => r.Action == "user.registered" && r.EntityType == "User" && r.EntityId == user.UserId.ToString());
        Assert.Equal(2, rows.Count(r => r.Action == "user.signed_in" && r.EntityId == user.UserId.ToString()));
        Assert.All(rows, r => Assert.False(string.IsNullOrWhiteSpace(r.CorrelationId)));
    }

    /// <summary>The runtime role the app connects with cannot change the schema.</summary>
    [Fact]
    public async Task Runtime_database_role_cannot_run_ddl()
    {
        await using var connection = new NpgsqlConnection(db.RuntimeConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);

        foreach (var ddl in new[] { "CREATE TABLE attacker (id int)", """DROP TABLE "AuditLog" """, """ALTER TABLE "Accounts" ADD COLUMN x int""", "CREATE TEMP TABLE t (id int)" })
        {
            await using var command = new NpgsqlCommand(ddl, connection);
            var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
            Assert.True(error.SqlState is PostgresErrorCodes.InsufficientPrivilege, $"{ddl}: {error.SqlState}");
        }
    }

    /// <summary>The audit log is append-only for the runtime role: no UPDATE, no DELETE, no TRUNCATE.</summary>
    [Fact]
    public async Task Runtime_database_role_cannot_change_or_delete_audit_rows()
    {
        await using var connection = new NpgsqlConnection(db.RuntimeConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);

        foreach (var sql in new[] { """DELETE FROM "AuditLog" """, """UPDATE "AuditLog" SET "Action" = 'x'""", """TRUNCATE "AuditLog" """, """DELETE FROM "Accounts" """ })
        {
            await using var command = new NpgsqlCommand(sql, connection);
            var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
            Assert.True(error.SqlState is PostgresErrorCodes.InsufficientPrivilege, $"{sql}: {error.SqlState}");
        }
    }

    private async Task<List<AuditRow>> ReadAuditAsync(Guid actor)
    {
        await using var connection = new NpgsqlConnection(db.SuperuserConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(
            """SELECT "ActorUserId", "Action", "EntityType", "EntityId", "OccurredAt", "CorrelationId" FROM "AuditLog" WHERE "ActorUserId" = @actor""",
            connection);
        command.Parameters.AddWithValue("actor", actor);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var rows = new List<AuditRow>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            rows.Add(new AuditRow(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                await reader.GetFieldValueAsync<DateTimeOffset>(4, TestContext.Current.CancellationToken),
                reader.GetString(5)));
        }

        return rows;
    }

    private sealed record AuditRow(Guid ActorUserId, string Action, string EntityType, string EntityId, DateTimeOffset OccurredAt, string CorrelationId);
}
