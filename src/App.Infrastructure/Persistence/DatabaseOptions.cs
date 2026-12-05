using System.ComponentModel.DataAnnotations;
using Npgsql;

namespace App.Infrastructure.Persistence;

/// <summary>
/// Database connection settings. Host, name and user are ordinary configuration; the password is a
/// secret and comes only from user-secrets (development), an environment variable or a file in
/// /run/secrets (containers). The connection string is assembled here, so no committed file ever
/// holds a credential-bearing connection string. Validated at startup (ValidateOnStart).
/// </summary>
public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    [Required]
    public string Host { get; set; } = string.Empty;

    [Range(1, 65535)]
    public int Port { get; set; } = 5432;

    [Required]
    public string Name { get; set; } = string.Empty;

    [Required]
    public string Username { get; set; } = string.Empty;

    [Required]
    public string Password { get; set; } = string.Empty;

    /// <summary>Npgsql SSL mode (Disable, Prefer, Require, VerifyCA, VerifyFull).</summary>
    public SslMode SslMode { get; set; } = SslMode.Prefer;

    public string BuildConnectionString() => new NpgsqlConnectionStringBuilder
    {
        Host = Host,
        Port = Port,
        Database = Name,
        Username = Username,
        Password = Password,
        SslMode = SslMode,

        // The chiseled runtime image has no Kerberos library; GSS encryption is not used here.
        GssEncryptionMode = GssEncryptionMode.Disable,
    }.ConnectionString;
}
