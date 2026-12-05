using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace App.Api.Composition;

public static class Observability
{
    /// <summary>
    /// Traces and metrics go to an OTLP collector only when OTEL_EXPORTER_OTLP_ENDPOINT is set;
    /// otherwise OpenTelemetry is not registered at all. The exporter also reads the other standard
    /// OTEL_* variables (headers, protocol).
    /// </summary>
    public static void AddApiObservability(this IServiceCollection services, WebApplicationBuilder builder)
    {
        if (string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
        {
            return;
        }

        services.AddOpenTelemetry()
            .ConfigureResource(r => r.AddService(builder.Environment.ApplicationName))
            .WithTracing(t => t
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddSource("Npgsql")
                .AddOtlpExporter())
            .WithMetrics(m => m
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddMeter("Npgsql")
                .AddOtlpExporter());
    }
}
