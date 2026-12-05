using System.Text;

namespace App.Api.Logging;

/// <summary>Neutralizes caller-controlled text before it is logged (log injection, SR-18).</summary>
public static class LogSanitizer
{
    public const int MaxLength = 256;

    /// <summary>Replaces control characters (CR, LF, tabs, ...) with '_' and truncates.</summary>
    public static string Clean(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var text = value.Length > MaxLength ? value[..MaxLength] : value;
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            builder.Append(char.IsControl(c) || c is (char)0x2028 or (char)0x2029 ? '_' : c);
        }

        return builder.ToString();
    }
}
