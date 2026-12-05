using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using App.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace App.Tests.Accounts;

public sealed class TransferTests(PostgresFixture db)
{
    /// <summary>
    /// SR-10: the transfer's statements run, then the operation fails before commit. Every balance
    /// must be unchanged and no transfer row may exist: debit, credit and audit are one transaction.
    /// </summary>
    [Fact]
    public async Task Failure_injected_mid_transfer_leaves_every_balance_unchanged()
    {
        var failure = new FailAfterAuditInsert();
        await using var factory = new AppFactory(db.Settings(), configureServices: s => s.AddSingleton<IInterceptor>(failure));
        using var user = await TestUsers.SignUpAsync(factory);
        var from = await user.OpenAccountAsync(100m, "from");
        var to = await user.OpenAccountAsync(5m, "to");

        failure.Armed = true;
        using var response = await user.TransferAsync(from.Id, to.Id, 40m, "atomic-" + Guid.NewGuid().ToString("N"));
        failure.Armed = false;

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.True(failure.Fired, "the injected failure did not run");
        Assert.Equal(100m, (await user.GetAccountAsync(from.Id)).Balance);
        Assert.Equal(5m, (await user.GetAccountAsync(to.Id)).Balance);
        Assert.Equal(0, await CountAsync("""SELECT count(*) FROM "Transfers" WHERE "FromAccountId" = @id""", from.Id));
    }

    /// <summary>SR-11: parallel debits never overdraw; the row lock serializes them.</summary>
    [Fact]
    public async Task Parallel_transfers_never_overdraw_the_balance()
    {
        await using var factory = new AppFactory(db.Settings());
        using var user = await TestUsers.SignUpAsync(factory);
        var from = await user.OpenAccountAsync(100m, "from");
        var to = await user.OpenAccountAsync(0m, "to");

        var attempts = Enumerable.Range(0, 10).Select(i => user.TransferAsync(from.Id, to.Id, 30m, $"parallel-{i}-{Guid.NewGuid():N}"));
        var responses = await Task.WhenAll(attempts);
        var statuses = responses.Select(r => r.StatusCode).ToList();
        foreach (var r in responses)
        {
            r.Dispose();
        }

        Assert.Equal(3, statuses.Count(s => s == HttpStatusCode.Created));
        Assert.Equal(7, statuses.Count(s => s == HttpStatusCode.Conflict));
        Assert.Equal(10m, (await user.GetAccountAsync(from.Id)).Balance);
        Assert.Equal(90m, (await user.GetAccountAsync(to.Id)).Balance);
    }

    /// <summary>SR-11: the same idempotency key, sent again or in parallel, is applied once.</summary>
    [Fact]
    public async Task Replayed_transfer_with_same_idempotency_key_is_applied_once()
    {
        await using var factory = new AppFactory(db.Settings());
        using var user = await TestUsers.SignUpAsync(factory);
        var from = await user.OpenAccountAsync(100m, "from");
        var to = await user.OpenAccountAsync(0m, "to");
        var key = "replay-" + Guid.NewGuid().ToString("N");

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => user.TransferAsync(from.Id, to.Id, 25m, key)));
        var transfers = new List<TransferDto>();
        foreach (var r in responses)
        {
            Assert.True(r.StatusCode is HttpStatusCode.Created or HttpStatusCode.OK, $"got {(int)r.StatusCode}");
            transfers.Add((await r.Content.ReadFromJsonAsync<TransferDto>(TestContext.Current.CancellationToken))!);
            r.Dispose();
        }

        Assert.Single(transfers.Select(t => t.Id).Distinct());
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(75m, (await user.GetAccountAsync(from.Id)).Balance);
        Assert.Equal(25m, (await user.GetAccountAsync(to.Id)).Balance);

        using var reused = await user.TransferAsync(from.Id, to.Id, 26m, key);
        Assert.Equal(HttpStatusCode.Conflict, reused.StatusCode);
    }

    private async Task<long> CountAsync(string sql, Guid id)
    {
        await using var connection = new NpgsqlConnection(db.SuperuserConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", id);
        return (long)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    /// <summary>Throws after the batch holding the audit insert has executed, before commit.</summary>
    private sealed class FailAfterAuditInsert : DbCommandInterceptor
    {
        public volatile bool Armed;
        public volatile bool Fired;

        public override ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            if (Armed && command.CommandText.Contains("INSERT INTO \"AuditLog\"", StringComparison.Ordinal))
            {
                Fired = true;
                throw new InvalidOperationException("Injected failure after the transfer statements ran.");
            }

            return base.ReaderExecutedAsync(command, eventData, result, cancellationToken);
        }
    }
}
