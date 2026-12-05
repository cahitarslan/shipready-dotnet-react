using App.Api.Composition;

// "migrate" applies EF Core migrations with the owner role and exits. It is a separate step
// (compose service "migrate", CI or a release job); the web app never migrates on startup.
if (args.Length > 0 && string.Equals(args[0], "migrate", StringComparison.Ordinal))
{
    return await MigrateCommand.RunAsync(args[1..]);
}

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddContainerSecrets();
builder.AddApiServices();

var app = builder.Build();
app.UseApiPipeline();
await app.RunAsync();
return 0;

/// <summary>Entry point; public and partial so integration tests can host it.</summary>
public partial class Program;
