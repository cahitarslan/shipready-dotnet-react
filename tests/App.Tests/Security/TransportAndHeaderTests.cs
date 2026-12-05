using System.Net;
using App.Tests.Infrastructure;

namespace App.Tests.Security;

public sealed class TransportAndHeaderTests(PostgresFixture db)
{
    /// <summary>SR-13: plain HTTP is redirected to HTTPS; HTTPS responses carry HSTS for a year with subdomains.</summary>
    [Fact]
    public async Task Http_is_redirected_and_https_responses_send_hsts()
    {
        await using var factory = new AppFactory(db.Settings());
        using var http = factory.CreateClient(new() { BaseAddress = new Uri("http://shipready.test"), AllowAutoRedirect = false });
        using var redirect = await http.GetAsync("/api/accounts", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.PermanentRedirect, redirect.StatusCode);
        Assert.Equal(Uri.UriSchemeHttps, redirect.Headers.Location?.Scheme);

        using var https = factory.CreateHttpsClient();
        using var response = await https.GetAsync("/health/live", TestContext.Current.CancellationToken);
        var hsts = Assert.Single(response.Headers.GetValues("Strict-Transport-Security"));
        var maxAge = hsts.Split(';', StringSplitOptions.TrimEntries).Single(p => p.StartsWith("max-age=", StringComparison.Ordinal));
        Assert.True(long.Parse(maxAge["max-age=".Length..], System.Globalization.CultureInfo.InvariantCulture) >= 31_536_000, hsts);
        Assert.Contains("includeSubDomains", hsts, StringComparison.Ordinal);
    }

    /// <summary>SR-14: public, unauthorized and not-found responses all carry the security headers.</summary>
    [Fact]
    public async Task Responses_carry_security_headers()
    {
        await using var factory = new AppFactory(db.Settings());
        using var client = factory.CreateHttpsClient();

        foreach (var path in new[] { "/health/live", "/api/accounts", "/no-such-page" })
        {
            using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);
            var csp = Header(response, "Content-Security-Policy");
            Assert.Contains("frame-ancestors 'none'", csp, StringComparison.Ordinal);
            Assert.Contains("default-src 'self'", csp, StringComparison.Ordinal);
            Assert.Contains("script-src 'self'", csp, StringComparison.Ordinal);
            Assert.Equal("nosniff", Header(response, "X-Content-Type-Options"));
            Assert.Equal("strict-origin-when-cross-origin", Header(response, "Referrer-Policy"));
            Assert.Equal("DENY", Header(response, "X-Frame-Options"));
        }
    }

    /// <summary>SR-15: the OpenAPI document and the docs UI do not exist in Production, even for a signed-in user.</summary>
    [Fact]
    public async Task Api_docs_return_404_in_production()
    {
        await using var production = new AppFactory(db.Settings());
        using var user = await TestUsers.SignUpAsync(production);
        foreach (var path in new[] { "/docs", "/docs/v1", "/openapi/v1.json" })
        {
            using var response = await user.Http.GetAsync(path, TestContext.Current.CancellationToken);
            Assert.True(response.StatusCode == HttpStatusCode.NotFound, $"{path} returned {(int)response.StatusCode} in Production");
        }

        // Positive control: in Development the same routes exist, so the 404 above is the control.
        await using var development = new AppFactory(db.Settings(), environment: "Development");
        using var dev = development.CreateHttpsClient();
        using var openApi = await dev.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, openApi.StatusCode);
    }

    private static string Header(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values) ? string.Join(",", values) : $"<missing {name} on {(int)response.StatusCode}>";
}
