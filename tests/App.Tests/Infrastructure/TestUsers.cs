using System.Net;
using System.Net.Http.Json;

namespace App.Tests.Infrastructure;

public sealed record AntiforgeryTokenDto(string Token);

public sealed record MeDto(Guid Id, string? Email, IReadOnlyList<string> Roles);

public sealed record AccountDto(Guid Id, string Name, decimal Balance, DateTimeOffset CreatedAt);

public sealed record TransferDto(Guid Id, Guid FromAccountId, Guid ToAccountId, decimal Amount, DateTimeOffset CreatedAt);

/// <summary>An HttpClient signed in through the real cookie endpoints, with a valid CSRF header.</summary>
public sealed class SignedInClient(HttpClient http, Guid userId, string email, string password) : IDisposable
{
    public HttpClient Http { get; } = http;

    public Guid UserId { get; } = userId;

    public string Email { get; } = email;

    public string Password { get; } = password;

    public async Task<AccountDto> OpenAccountAsync(decimal initialDeposit, string name = "Main")
    {
        using var response = await Http.PostAsJsonAsync("/api/accounts", new { name, initialDeposit });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AccountDto>())!;
    }

    public async Task<AccountDto> GetAccountAsync(Guid id) =>
        (await Http.GetFromJsonAsync<AccountDto>($"/api/accounts/{id}"))!;

    public async Task<HttpResponseMessage> TransferAsync(Guid from, Guid to, decimal amount, string idempotencyKey)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/transfers")
        {
            Content = JsonContent.Create(new { fromAccountId = from, toAccountId = to, amount }),
        };
        request.Headers.Add("Idempotency-Key", idempotencyKey);
        return await Http.SendAsync(request);
    }

    public void Dispose() => Http.Dispose();
}

public static class TestUsers
{
    public const string CsrfHeader = "X-XSRF-TOKEN";

    public static string NewEmail() => $"user-{Guid.NewGuid():N}@example.test";

    public static string NewPassword() => Guid.NewGuid().ToString("N");

    public static async Task<SignedInClient> SignUpAsync(AppFactory factory)
    {
        var email = NewEmail();
        var password = NewPassword();
        var http = factory.CreateHttpsClient();
        await RefreshCsrfTokenAsync(http);

        using (var register = await http.PostAsJsonAsync("/api/auth/register", new { email, password }))
        {
            Assert.Equal(HttpStatusCode.NoContent, register.StatusCode);
        }

        await LoginAsync(http, email, password);
        var me = await http.GetFromJsonAsync<MeDto>("/api/auth/me");
        return new SignedInClient(http, me!.Id, email, password);
    }

    /// <summary>Logs in on an existing client and refreshes its CSRF token for the new identity.</summary>
    public static async Task LoginAsync(HttpClient http, string email, string password)
    {
        await RefreshCsrfTokenAsync(http);
        using (var login = await http.PostAsJsonAsync("/api/auth/login", new { email, password }))
        {
            Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        }

        await RefreshCsrfTokenAsync(http);
    }

    public static async Task RefreshCsrfTokenAsync(HttpClient http)
    {
        var token = await http.GetFromJsonAsync<AntiforgeryTokenDto>("/api/auth/antiforgery");
        http.DefaultRequestHeaders.Remove(CsrfHeader);
        http.DefaultRequestHeaders.Add(CsrfHeader, token!.Token);
    }
}
