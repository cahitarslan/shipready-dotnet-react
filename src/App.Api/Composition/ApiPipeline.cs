using App.Api.Endpoints;
using App.Api.Logging;
using App.Api.Security;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Scalar.AspNetCore;

namespace App.Api.Composition;

public static class ApiPipeline
{
    public static WebApplication UseApiPipeline(this WebApplication app)
    {
        app.UseMiddleware<RequestLoggingMiddleware>();
        app.UseSecurityHeaders();

        // Unhandled exceptions become a generic RFC 9457 body with a traceId only (SR-16);
        // empty 4xx/5xx responses get a problem body too.
        app.UseExceptionHandler();
        app.UseStatusCodePages();

        if (!app.Environment.IsDevelopment())
        {
            app.UseHsts();
        }

        app.UseHttpsRedirection();

        // The built React app (wwwroot) is public and same-origin with the API.
        app.UseDefaultFiles();
        app.UseStaticFiles();

        app.UseRouting();
        app.UseAuthentication();
        app.UseRateLimiter();
        app.UseAuthorization();
        app.UseMiddleware<AntiforgeryValidationMiddleware>();

        // SR-15: API description and the docs UI exist in Development only.
        if (app.Environment.IsDevelopment())
        {
            app.MapOpenApi().AllowAnonymous();
            app.MapScalarApiReference(SecurityHeaderPolicies.DocsPath, _ => { }).AllowAnonymous();
        }

        // SR-23: liveness has no dependency checks; readiness checks the database.
        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false })
            .AllowAnonymous()
            .DisableRateLimiting();
        app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") })
            .AllowAnonymous()
            .DisableRateLimiting();

        app.MapAuthEndpoints();
        app.MapAccountEndpoints();
        app.MapAdminEndpoints();
        return app;
    }
}
