using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace App.Tests.Infrastructure;

/// <summary>
/// Hosts the real Program in memory. Defaults to the Production environment, so tests see the
/// configuration that ships (HSTS on, docs off, generic errors).
/// </summary>
public sealed class AppFactory(
    IReadOnlyDictionary<string, string?> settings,
    string environment = "Production",
    Action<IServiceCollection>? configureServices = null,
    LogCapture? logs = null) : WebApplicationFactory<Program>
{
    /// <summary>Not localhost, because ASP.NET Core never sends HSTS to localhost.</summary>
    public static readonly Uri HttpsBase = new("https://shipready.test");

    public HttpClient CreateHttpsClient(bool handleCookies = true) => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = HttpsBase,
        AllowAutoRedirect = false,
        HandleCookies = handleCookies,
    });

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings));
        builder.ConfigureTestServices(services => configureServices?.Invoke(services));
        if (logs is not null)
        {
            builder.ConfigureLogging(l => l.AddProvider(logs));
        }
    }
}
