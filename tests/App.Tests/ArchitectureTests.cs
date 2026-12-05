using App.Application.Accounts;
using App.Domain.Accounts;

namespace App.Tests;

/// <summary>Layering: the inner layers do not depend on infrastructure, EF Core or ASP.NET Core.</summary>
public sealed class ArchitectureTests
{
    [Fact]
    public void Domain_depends_on_nothing_but_the_base_class_library()
    {
        var references = typeof(Account).Assembly.GetReferencedAssemblies().Select(a => a.Name!).ToList();
        Assert.All(references, name => Assert.True(name.StartsWith("System", StringComparison.Ordinal) || name == "netstandard", $"Domain references {name}"));
    }

    [Fact]
    public void Application_does_not_depend_on_infrastructure_ef_core_or_aspnetcore()
    {
        var references = typeof(AccountService).Assembly.GetReferencedAssemblies().Select(a => a.Name!).ToList();
        string[] forbidden = ["App.Infrastructure", "App.Api", "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore", "Npgsql"];
        Assert.All(references, name => Assert.DoesNotContain(forbidden, f => name.StartsWith(f, StringComparison.Ordinal)));
        Assert.Contains("App.Domain", references);
    }
}
