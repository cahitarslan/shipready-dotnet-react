using App.Application.Abstractions;
using Microsoft.AspNetCore.Http.HttpResults;

namespace App.Api.Endpoints;

/// <summary>Function-level authorization example (SR-06): only the Admin role may read the audit log.</summary>
public static class AdminEndpoints
{
    public const string AdminPolicy = "admin";
    public const string AdminRole = "Admin";

    public static IEndpointRouteBuilder MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/admin/audit", ListAuditAsync).RequireAuthorization(AdminPolicy).WithTags("Admin");
        return app;
    }

    private static async Task<Ok<IReadOnlyList<AuditRecordDto>>> ListAuditAsync(IAuditTrail audit, CancellationToken ct, int take = 50) =>
        TypedResults.Ok(await audit.ListRecentAsync(take, ct));
}
