using System.Net;
using System.Text.Json;
using App.Application.Abstractions;
using App.Domain.Accounts;
using App.Domain.Transfers;
using App.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace App.Tests.Security;

public sealed class ErrorAndLoggingTests(PostgresFixture db)
{
    private const string SecretInException = "Host=db;Password=leaked-in-exception";

    /// <summary>SR-16: an unexpected failure returns a generic problem body with a trace ID and nothing internal.</summary>
    [Fact]
    public async Task Unexpected_error_returns_generic_problem_with_trace_id_only()
    {
        await using var factory = new AppFactory(db.Settings(), configureServices: s => s.AddScoped<IAccountRepository>(_ => new ExplodingRepository()));
        using var user = await TestUsers.SignUpAsync(factory);

        using var response = await user.Http.GetAsync("/api/accounts", TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(body);
        Assert.False(string.IsNullOrWhiteSpace(json.RootElement.GetProperty("traceId").GetString()));
        Assert.DoesNotContain("leaked-in-exception", body, StringComparison.Ordinal);
        Assert.DoesNotContain(nameof(ExplodingRepository), body, StringComparison.Ordinal);
        Assert.DoesNotContain(" at ", body, StringComparison.Ordinal);
        Assert.DoesNotContain("exception", body, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>SR-18: credentials sent by the caller never reach the logs, and CR/LF input cannot forge log lines.</summary>
    [Fact]
    public async Task Logs_hold_no_credentials_and_neutralize_line_breaks()
    {
        using var logs = new LogCapture();
        await using var factory = new AppFactory(db.Settings(), logs: logs);
        using var user = await TestUsers.SignUpAsync(factory);

        const string bearer = "Bearer eyJhbGciOiJIUzI1NiJ9.c2VjcmV0LXRva2VuLWJvZHk.c2lnbmF0dXJl";
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/accounts/%0D%0AFORGED%20admin%20login%20ok?access_token=query-secret-value");
        request.Headers.TryAddWithoutValidation("Authorization", bearer);
        request.Headers.TryAddWithoutValidation("X-Api-Key", "header-secret-value");
        using var response = await user.Http.SendAsync(request, TestContext.Current.CancellationToken);

        var entries = logs.Entries;
        // The request line itself is logged, with CR and LF replaced, so the control was exercised.
        Assert.Contains(entries, e => e.Message.Contains("__FORGED", StringComparison.Ordinal));
        foreach (var entry in entries)
        {
            var text = string.Join("\n", entry.Message, entry.State, entry.Exception);
            Assert.DoesNotContain("c2VjcmV0LXRva2VuLWJvZHk", text, StringComparison.Ordinal);
            Assert.DoesNotContain("query-secret-value", text, StringComparison.Ordinal);
            Assert.DoesNotContain("header-secret-value", text, StringComparison.Ordinal);
            Assert.DoesNotContain(user.Password, text, StringComparison.Ordinal);
            Assert.False(entry.Message.Contains('\r', StringComparison.Ordinal) || entry.Message.Contains('\n', StringComparison.Ordinal), $"multi-line log entry from {entry.Category}: {entry.Message}");
        }
    }

    private sealed class ExplodingRepository : IAccountRepository
    {
        public Task<IReadOnlyList<Account>> ListByOwnerAsync(Guid ownerId, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Database exploded: " + SecretInException);

        public Task<Account?> FindOwnedAsync(Guid accountId, Guid ownerId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<Account>> LockOwnedAsync(IReadOnlyCollection<Guid> accountIds, Guid ownerId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Transfer?> FindTransferAsync(Guid ownerId, string idempotencyKey, CancellationToken cancellationToken) => throw new NotSupportedException();

        public void Add(Account account) => throw new NotSupportedException();

        public void Add(Transfer transfer) => throw new NotSupportedException();
    }
}
