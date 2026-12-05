using System.Net;
using System.Net.Http.Json;
using System.Text;
using App.Tests.Infrastructure;

namespace App.Tests.Accounts;

public sealed class ValidationTests(PostgresFixture db)
{
    /// <summary>SR-08: out-of-range, over-limit, badly typed and malformed input is rejected with 400 and changes nothing.</summary>
    [Fact]
    public async Task Invalid_input_is_rejected_with_400()
    {
        await using var factory = new AppFactory(db.Settings());
        using var user = await TestUsers.SignUpAsync(factory);
        var ct = TestContext.Current.CancellationToken;

        var badAccounts = new object[]
        {
            new { name = "negative", initialDeposit = -1m },
            new { name = "over the limit", initialDeposit = 1_000_000.01m },
            new { name = "three decimals", initialDeposit = 1.001m },
            new { name = "", initialDeposit = 1m },
            new { name = new string('x', 101), initialDeposit = 1m },
        };
        foreach (var body in badAccounts)
        {
            using var response = await user.Http.PostAsJsonAsync("/api/accounts", body, ct);
            Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"{body} returned {(int)response.StatusCode}");
        }

        foreach (var raw in new[] { """{"name":"wrong type","initialDeposit":"lots"}""", """{"name":"x","initialDeposit":""", "not json" })
        {
            using var content = new StringContent(raw, Encoding.UTF8, "application/json");
            using var response = await user.Http.PostAsync("/api/accounts", content, ct);
            Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"{raw} returned {(int)response.StatusCode}");
        }

        var a = await user.OpenAccountAsync(100m, "a");
        var b = await user.OpenAccountAsync(0m, "b");
        foreach (var (amount, key) in new[] { (0m, "zero"), (-5m, "negative"), (1_000_000.01m, "too-big"), (0.001m, "precision"), (1m, "bad key!") })
        {
            using var response = await user.TransferAsync(a.Id, b.Id, amount, key);
            Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"transfer {amount} with key '{key}' returned {(int)response.StatusCode}");
        }

        using (var same = await user.TransferAsync(a.Id, a.Id, 1m, "same-account"))
        {
            Assert.Equal(HttpStatusCode.BadRequest, same.StatusCode);
        }

        var accounts = await user.Http.GetFromJsonAsync<List<AccountDto>>("/api/accounts", ct);
        Assert.Equal(2, accounts!.Count);
        Assert.Equal(100m, (await user.GetAccountAsync(a.Id)).Balance);
    }
}
