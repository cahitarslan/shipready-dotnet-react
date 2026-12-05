using System.Security.Cryptography;
using System.Text;
using App.Infrastructure.Persistence;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(App.Tests.Infrastructure.PostgresFixture))]

namespace App.Tests.Infrastructure;

/// <summary>
/// One PostgreSQL container per test run, on a random host port. It runs the real
/// db/init/01-roles.sh with freshly generated passwords, then applies the migrations as the owner
/// role, exactly like the compose "migrate" step. The app under test connects as app_runtime.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    /// <summary>Same image as compose.yaml (tag and digest).</summary>
    public const string Image = "postgres:18.7-alpine3.24@sha256:0115267ab5a509022df9319c77be365cef335adb71556c75f60f5360ee247e71";

    public const string DatabaseName = "app";

    private readonly string ownerPassword = NewPassword();
    private readonly string runtimePassword = NewPassword();
    private PostgreSqlContainer? container;

    private PostgreSqlContainer Container => container ?? throw new InvalidOperationException("Fixture not started.");

    public string OwnerConnectionString => ConnectionString("app_owner", ownerPassword);

    public string RuntimeConnectionString => ConnectionString("app_runtime", runtimePassword);

    /// <summary>Superuser of the test container, for assertions that must bypass app grants.</summary>
    public string SuperuserConnectionString => new NpgsqlConnectionStringBuilder(Container.GetConnectionString()) { Database = DatabaseName }.ConnectionString;

    public async ValueTask InitializeAsync()
    {
        var initScript = await File.ReadAllBytesAsync(Path.Combine(RepoPaths.Root, "db", "init", "01-roles.sh"));
        container = new PostgreSqlBuilder(Image)
            .WithResourceMapping(initScript, FilePath.Of("/docker-entrypoint-initdb.d/01-roles.sh"), fileMode: Unix.FileMode755)
            .WithResourceMapping(Encoding.UTF8.GetBytes(ownerPassword), FilePath.Of("/run/secrets/db_owner_password"))
            .WithResourceMapping(Encoding.UTF8.GetBytes(runtimePassword), FilePath.Of("/run/secrets/db_runtime_password"))
            .Build();
        await container.StartAsync();
        await MigrateAsOwnerAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (container is not null)
        {
            await container.DisposeAsync();
        }
    }

    /// <summary>App configuration pointing at this database as the runtime role, plus test defaults.</summary>
    public Dictionary<string, string?> Settings(IReadOnlyDictionary<string, string?>? overrides = null)
    {
        var settings = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["Database:Host"] = Container.Hostname,
            ["Database:Port"] = Container.GetMappedPublicPort(PostgreSqlBuilder.PostgreSqlPort).ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Database:Name"] = DatabaseName,
            ["Database:Username"] = "app_runtime",
            ["Database:Password"] = runtimePassword,
            ["Database:SslMode"] = "Disable",

            // Generous limits so unrelated tests never hit them; RateLimitTests lowers them.
            ["RateLimiting:PerUserPermitLimit"] = "100000",
            ["RateLimiting:AnonymousPermitLimit"] = "100000",
            ["RateLimiting:AuthPermitLimit"] = "100000",

            // Keep test output readable; LogCapture still sees everything the app logs.
            ["Logging:Console:LogLevel:Default"] = "None",
        };
        foreach (var (key, value) in overrides ?? new Dictionary<string, string?>())
        {
            settings[key] = value;
        }

        return settings;
    }

    private string ConnectionString(string user, string password) => new NpgsqlConnectionStringBuilder
    {
        Host = Container.Hostname,
        Port = Container.GetMappedPublicPort(PostgreSqlBuilder.PostgreSqlPort),
        Database = DatabaseName,
        Username = user,
        Password = password,
        SslMode = SslMode.Disable,
    }.ConnectionString;

    private async Task MigrateAsOwnerAsync()
    {
        // The image restarts once after running init scripts; retry until the final server is up.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(OwnerConnectionString).Options;
                await using var db = new AppDbContext(options);
                await db.Database.MigrateAsync();
                return;
            }
            catch (NpgsqlException) when (attempt < 30)
            {
                await Task.Delay(TimeSpan.FromSeconds(1));
            }
        }
    }

    private static string NewPassword() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
}
