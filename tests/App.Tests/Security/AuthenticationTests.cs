using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using App.Tests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace App.Tests.Security;

public sealed partial class AuthenticationTests(PostgresFixture db)
{
    private const string SessionCookie = "__Host-app-session";
    private const string AntiforgeryCookie = "__Host-app-antiforgery";

    /// <summary>SR-04: every endpoint that is not explicitly public demands an individual identity.</summary>
    [Fact]
    public async Task Every_protected_endpoint_returns_401_without_credentials_or_with_a_static_key()
    {
        await using var factory = new AppFactory(db.Settings());
        using var client = factory.CreateHttpsClient(handleCookies: false);

        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is null)
            .ToList();
        Assert.True(endpoints.Count >= 6, $"expected the protected API surface, found {endpoints.Count} endpoints");

        foreach (var endpoint in endpoints)
        {
            var path = RouteParameter().Replace(endpoint.RoutePattern.RawText!, Guid.NewGuid().ToString());
            var methods = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["GET"];
            foreach (var method in methods)
            {
                foreach (var (header, value) in new[] { ("", ""), ("X-Api-Key", "static-shared-key"), ("Authorization", "Bearer static-shared-key") })
                {
                    using var request = new HttpRequestMessage(new HttpMethod(method), path);
                    if (header.Length > 0)
                    {
                        request.Headers.TryAddWithoutValidation(header, value);
                    }

                    using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
                    Assert.True(
                        response.StatusCode == HttpStatusCode.Unauthorized,
                        $"{method} {path} with '{header}' returned {(int)response.StatusCode}, expected 401");
                }
            }
        }
    }

    /// <summary>SR-05: the session cookie is accepted only when intact, issued for sessions and not expired.</summary>
    [Fact]
    public async Task Tampered_foreign_purpose_and_expired_session_cookies_are_rejected()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var factory = new AppFactory(db.Settings(), configureServices: s => s.AddSingleton<TimeProvider>(clock));
        using var client = factory.CreateHttpsClient(handleCookies: false);
        var (session, antiforgery) = await SignUpAndLoginRawAsync(client);

        Assert.Equal(HttpStatusCode.OK, await MeStatusAsync(client, SessionCookie, session));

        var tampered = session[..20] + (session[20] == 'A' ? 'B' : 'A') + session[21..];
        Assert.Equal(HttpStatusCode.Unauthorized, await MeStatusAsync(client, SessionCookie, tampered));

        // A value protected by the same key ring for another purpose (the antiforgery cookie)
        // must not authenticate: data protection purposes play the role of an audience.
        Assert.Equal(HttpStatusCode.Unauthorized, await MeStatusAsync(client, SessionCookie, antiforgery));

        clock.Advance(TimeSpan.FromHours(8) + TimeSpan.FromMinutes(1));
        Assert.Equal(HttpStatusCode.Unauthorized, await MeStatusAsync(client, SessionCookie, session));
    }

    /// <summary>CSRF: a state-changing request from a signed-in browser without the token is refused.</summary>
    [Fact]
    public async Task State_changing_request_without_antiforgery_token_is_rejected()
    {
        await using var factory = new AppFactory(db.Settings());
        using var user = await TestUsers.SignUpAsync(factory);
        user.Http.DefaultRequestHeaders.Remove(TestUsers.CsrfHeader);

        using var response = await user.Http.PostAsJsonAsync("/api/accounts", new { name = "csrf", initialDeposit = 10m }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var accounts = await user.Http.GetFromJsonAsync<List<AccountDto>>("/api/accounts", TestContext.Current.CancellationToken);
        Assert.Empty(accounts!);
    }

    /// <summary>No account enumeration: registering an e-mail that already has an account answers exactly like a new one.</summary>
    [Fact]
    public async Task Registering_an_existing_email_answers_like_a_new_registration()
    {
        await using var factory = new AppFactory(db.Settings());
        using var client = factory.CreateHttpsClient();
        await TestUsers.RefreshCsrfTokenAsync(client);
        var email = TestUsers.NewEmail();
        var password = TestUsers.NewPassword();

        using var fresh = await client.PostAsJsonAsync("/api/auth/register", new { email, password }, TestContext.Current.CancellationToken);
        using var again = await client.PostAsJsonAsync("/api/auth/register", new { email, password = TestUsers.NewPassword() }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, fresh.StatusCode);
        Assert.Equal(fresh.StatusCode, again.StatusCode);
        Assert.Equal(
            await fresh.Content.ReadAsStringAsync(TestContext.Current.CancellationToken),
            await again.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        // A weak password is refused the same way for a taken and for a free address.
        using var weakTaken = await client.PostAsJsonAsync("/api/auth/register", new { email, password = "short" }, TestContext.Current.CancellationToken);
        using var weakFree = await client.PostAsJsonAsync("/api/auth/register", new { email = TestUsers.NewEmail(), password = "short" }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, weakTaken.StatusCode);
        Assert.Equal(weakFree.StatusCode, weakTaken.StatusCode);

        // The second registration changed nothing: the original password still signs in.
        await TestUsers.LoginAsync(client, email, password);
    }

    private static async Task<HttpStatusCode> MeStatusAsync(HttpClient client, string cookieName, string cookieValue)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        request.Headers.Add("Cookie", $"{cookieName}={cookieValue}");
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        return response.StatusCode;
    }

    /// <summary>Registers and logs in without a cookie container, returning the raw cookie values.</summary>
    private static async Task<(string Session, string Antiforgery)> SignUpAndLoginRawAsync(HttpClient client)
    {
        var email = TestUsers.NewEmail();
        var password = TestUsers.NewPassword();

        using var tokenResponse = await client.GetAsync("/api/auth/antiforgery", TestContext.Current.CancellationToken);
        var token = (await tokenResponse.Content.ReadFromJsonAsync<AntiforgeryTokenDto>(TestContext.Current.CancellationToken))!.Token;
        var antiforgery = CookieValue(tokenResponse, AntiforgeryCookie);

        foreach (var path in new[] { "/api/auth/register", "/api/auth/login" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(new { email, password }) };
            request.Headers.Add("Cookie", $"{AntiforgeryCookie}={antiforgery}");
            request.Headers.Add(TestUsers.CsrfHeader, token);
            using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
            Assert.True(response.IsSuccessStatusCode, $"{path} returned {(int)response.StatusCode}");
            if (path.EndsWith("login", StringComparison.Ordinal))
            {
                return (CookieValue(response, SessionCookie), antiforgery);
            }
        }

        throw new InvalidOperationException("unreachable");
    }

    private static string CookieValue(HttpResponseMessage response, string name)
    {
        var header = response.Headers.GetValues("Set-Cookie").First(h => h.StartsWith(name + "=", StringComparison.Ordinal));
        return header[(name.Length + 1)..header.IndexOf(';', StringComparison.Ordinal)];
    }

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex RouteParameter();
}
