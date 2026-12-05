using System.Text.RegularExpressions;
using App.Tests.Infrastructure;
using Microsoft.Extensions.Options;

namespace App.Tests.Configuration;

public sealed partial class SecretConfigurationTests
{
    /// <summary>
    /// SR-02: with only the committed configuration and no injected secret, the service refuses to
    /// start and names the missing setting, instead of running with a default credential.
    /// </summary>
    [Fact]
    public async Task App_refuses_to_start_without_the_database_password_secret()
    {
        // Only a log setting is added: no database settings and no secret are injected.
        await using var factory = new AppFactory(new Dictionary<string, string?> { ["Logging:Console:LogLevel:Default"] = "None" });

        var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        var validation = FindInner<OptionsValidationException>(error);
        Assert.NotNull(validation);
        Assert.Contains("Password", validation.Message, StringComparison.Ordinal);
    }

    /// <summary>SR-02: committed configuration files hold no credential, only placeholders or nothing.</summary>
    [Fact]
    public void Committed_config_files_hold_no_password_or_connection_string_credential()
    {
        var root = RepoPaths.Root;
        var files = Directory.EnumerateFiles(Path.Combine(root, "src"), "appsettings*.json", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Concat(Directory.EnumerateFiles(root, "compose*.yaml"))
            .Concat(Directory.EnumerateFiles(root, ".env.example"))
            .ToList();
        Assert.NotEmpty(files);

        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            Assert.False(PasswordAssignment().IsMatch(text), $"{file} assigns a password value");
            Assert.False(ConnectionStringPassword().IsMatch(text), $"{file} holds a connection string with a password");
        }
    }

    private static T? FindInner<T>(Exception? e)
        where T : Exception
    {
        for (; e is not null; e = e.InnerException)
        {
            if (e is T match)
            {
                return match;
            }

            if (e is AggregateException aggregate)
            {
                return aggregate.InnerExceptions.Select(FindInner<T>).FirstOrDefault(x => x is not null);
            }
        }

        return null;
    }

    // "Password": "x" in JSON, or a key ending in "password" with a value on the same line in YAML
    // and env files. POSTGRES_PASSWORD_FILE-style indirections and secret names without a value pass.
    [GeneratedRegex("""(?im)(?:"[^"]*password"\s*:\s*"[^"]+")|(?:^[ \t-]*[\w.]*password[ \t]*[:=][ \t]*[^\s#])""")]
    private static partial Regex PasswordAssignment();

    [GeneratedRegex("(?i)(?:password|pwd)=[^;\"'\\s]+")]
    private static partial Regex ConnectionStringPassword();
}
