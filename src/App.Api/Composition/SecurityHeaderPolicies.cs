namespace App.Api.Composition;

public static class SecurityHeaderPolicies
{
    public const string DocsPath = "/docs";
    private const string DocsPolicy = "docs";

    /// <summary>
    /// SR-14. The CSP allows only same-origin scripts, styles, images and API calls, which is
    /// what the Vite production build needs (no inline script). Framing is denied twice:
    /// frame-ancestors 'none' and X-Frame-Options DENY for old browsers.
    /// </summary>
    public static IServiceCollection AddApiSecurityHeaders(this IServiceCollection services, IHostEnvironment environment)
    {
        services.AddSecurityHeaderPolicies(policies =>
        {
            policies.SetDefaultPolicy(p => p
                .AddContentTypeOptionsNoSniff()
                .AddFrameOptionsDeny()
                .AddReferrerPolicyStrictOriginWhenCrossOrigin()
                .AddCrossOriginOpenerPolicy(b => b.SameOrigin())
                .AddPermissionsPolicyWithDefaultSecureDirectives()
                .RemoveServerHeader()
                .AddContentSecurityPolicy(csp =>
                {
                    csp.AddDefaultSrc().Self();
                    csp.AddScriptSrc().Self();
                    csp.AddStyleSrc().Self();
                    csp.AddImgSrc().Self().Data();
                    csp.AddFontSrc().Self();
                    csp.AddConnectSrc().Self();
                    csp.AddObjectSrc().None();
                    csp.AddBaseUri().Self();
                    csp.AddFormAction().Self();
                    csp.AddFrameAncestors().None();
                }));

            // The Scalar UI needs inline script; it exists only in Development (SR-15), so the
            // relaxed policy can never apply in other environments.
            policies.AddPolicy(DocsPolicy, p => p
                .AddContentTypeOptionsNoSniff()
                .AddFrameOptionsDeny()
                .AddReferrerPolicyStrictOriginWhenCrossOrigin());

            policies.SetPolicySelector(ctx =>
                environment.IsDevelopment() && ctx.HttpContext.Request.Path.StartsWithSegments(DocsPath, StringComparison.OrdinalIgnoreCase)
                    ? ctx.ConfiguredPolicies[DocsPolicy]
                    : ctx.DefaultPolicy);
        });
        return services;
    }
}
