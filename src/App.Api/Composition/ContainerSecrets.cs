namespace App.Api.Composition;

public static class ContainerSecrets
{
    /// <summary>Directory where Docker and Kubernetes mount secret files.</summary>
    public const string DefaultDirectory = "/run/secrets";

    /// <summary>
    /// Reads secrets mounted as files: the file name is the configuration key with "__" as the
    /// section separator (for example "Database__Password"). Files with a dot in the name (such as
    /// a certificate) are not configuration values and are skipped. Override the directory with
    /// the SECRETS_DIRECTORY environment variable.
    /// </summary>
    public static IConfigurationBuilder AddContainerSecrets(this IConfigurationBuilder configuration)
    {
        var directory = Environment.GetEnvironmentVariable("SECRETS_DIRECTORY") ?? DefaultDirectory;
        if (!Path.IsPathFullyQualified(directory) || !Directory.Exists(directory))
        {
            return configuration;
        }

        return configuration.AddKeyPerFile(source =>
        {
            source.FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(directory);
            source.Optional = true;
            source.IgnoreCondition = name => name.Contains('.', StringComparison.Ordinal);
        });
    }
}
