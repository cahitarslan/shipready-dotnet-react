using System.Diagnostics;
using App.Api.Security;

namespace App.Api.Logging;

/// <summary>
/// One structured log line per request (SR-18). It logs method, sanitized path, status and timing
/// only: never headers, cookies, query strings or bodies, which may hold credentials. Framework
/// request logging is turned down to Warning in appsettings.json so it does not log raw paths.
/// </summary>
public sealed partial class RequestLoggingMiddleware(RequestDelegate next, ILogger<RequestLoggingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var started = Stopwatch.GetTimestamp();
        try
        {
            await next(context);
        }
        finally
        {
            if (logger.IsEnabled(LogLevel.Information))
            {
                var path = LogSanitizer.Clean(context.Request.Path.Value);
                var elapsedMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                var correlationId = context.GetCorrelationId();
                LogRequest(logger, context.Request.Method, path, context.Response.StatusCode, elapsedMs, correlationId);
            }
        }
    }

    [LoggerMessage(EventId = 1000, Level = LogLevel.Information, Message = "HTTP {Method} {Path} responded {StatusCode} in {ElapsedMs:0.0} ms (correlation {CorrelationId})")]
    private static partial void LogRequest(ILogger logger, string method, string path, int statusCode, double elapsedMs, string correlationId);
}
