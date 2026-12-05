using App.Infrastructure;

namespace App.Api.Composition;

/// <summary>
/// "dotnet App.Api.dll migrate": applies pending migrations and exits. Give it the owner (migrator)
/// role credentials; the running service gets the restricted runtime role instead.
/// </summary>
public static class MigrateCommand
{
    public static async Task<int> RunAsync(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);
        builder.Configuration.AddContainerSecrets();
        builder.Services.AddInfrastructure(builder.Configuration);
        using var host = builder.Build();
        await InfrastructureServices.MigrateDatabaseAsync(host.Services, CancellationToken.None);
        return 0;
    }
}
