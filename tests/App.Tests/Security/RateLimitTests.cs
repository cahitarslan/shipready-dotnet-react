using System.Net;
using System.Net.Http.Json;
using App.Tests.Infrastructure;

namespace App.Tests.Security;

public sealed class RateLimitTests(PostgresFixture db)
{
    /// <summary>SR-12: the per-user limit returns 429 with Retry-After, and is partitioned by user, not shared.</summary>
    [Fact]
    public async Task Exceeding_the_per_user_limit_returns_429_with_retry_after()
    {
        await using var factory = new AppFactory(db.Settings(new Dictionary<string, string?>
        {
            ["RateLimiting:PerUserPermitLimit"] = "5",
            ["RateLimiting:WindowSeconds"] = "60",
        }));
        using var alice = await TestUsers.SignUpAsync(factory);
        using var bob = await TestUsers.SignUpAsync(factory);

        HttpResponseMessage? limited = null;
        for (var i = 0; i < 10 && limited is null; i++)
        {
            var response = await alice.Http.GetAsync("/api/accounts", TestContext.Current.CancellationToken);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                limited = response;
            }
            else
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                response.Dispose();
            }
        }

        Assert.NotNull(limited);
        using (limited)
        {
            Assert.True(limited.Headers.RetryAfter?.Delta > TimeSpan.Zero, "429 must carry Retry-After");
        }

        // Bob has his own budget: Alice exhausting hers does not lock him out.
        using var bobResponse = await bob.Http.GetAsync("/api/accounts", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, bobResponse.StatusCode);
    }

    /// <summary>SR-12: login has its own stricter limit against password guessing.</summary>
    [Fact]
    public async Task Exceeding_the_login_limit_returns_429()
    {
        await using var factory = new AppFactory(db.Settings(new Dictionary<string, string?>
        {
            ["RateLimiting:AuthPermitLimit"] = "3",
            ["RateLimiting:WindowSeconds"] = "60",
        }));
        using var client = factory.CreateHttpsClient();
        await TestUsers.RefreshCsrfTokenAsync(client);

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 4; i++)
        {
            using var response = await client.PostAsJsonAsync(
                "/api/auth/login",
                new { email = "nobody@example.test", password = TestUsers.NewPassword() },
                TestContext.Current.CancellationToken);
            statuses.Add(response.StatusCode);
        }

        Assert.Equal([HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.TooManyRequests], statuses);
    }
}
