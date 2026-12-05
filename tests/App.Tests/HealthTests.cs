using System.Net;
using App.Tests.Infrastructure;

namespace App.Tests;

public sealed class HealthTests(PostgresFixture db)
{
    /// <summary>SR-23: liveness answers without dependencies; readiness is 503 while the database is unreachable and 200 when it is there.</summary>
    [Fact]
    public async Task Readiness_reflects_database_availability()
    {
        var unreachable = db.Settings(new Dictionary<string, string?>
        {
            ["Database:Host"] = "127.0.0.1",
            ["Database:Port"] = "1",
        });
        await using (var down = new AppFactory(unreachable))
        {
            using var client = down.CreateHttpsClient();
            using var live = await client.GetAsync("/health/live", TestContext.Current.CancellationToken);
            using var ready = await client.GetAsync("/health/ready", TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, live.StatusCode);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
        }

        await using var up = new AppFactory(db.Settings());
        using var upClient = up.CreateHttpsClient();
        using var upReady = await upClient.GetAsync("/health/ready", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, upReady.StatusCode);
    }
}
