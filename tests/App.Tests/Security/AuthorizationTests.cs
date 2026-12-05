using System.Net;
using System.Net.Http.Json;
using App.Api.Endpoints;
using App.Infrastructure.Identity;
using App.Tests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace App.Tests.Security;

public sealed class AuthorizationTests(PostgresFixture db)
{
    /// <summary>SR-06: function-level authorization denies by default; the admin endpoint needs the Admin role.</summary>
    [Fact]
    public async Task User_without_admin_role_gets_403_on_admin_endpoint()
    {
        await using var factory = new AppFactory(db.Settings());
        using var user = await TestUsers.SignUpAsync(factory);

        using var denied = await user.Http.GetAsync("/api/admin/audit", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        // Positive control: the same user with the role is let in, so the 403 came from the role check.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
            if (!await roles.RoleExistsAsync(AdminEndpoints.AdminRole))
            {
                await roles.CreateAsync(new IdentityRole<Guid>(AdminEndpoints.AdminRole));
            }

            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            var entity = await users.FindByIdAsync(user.UserId.ToString());
            Assert.True((await users.AddToRoleAsync(entity!, AdminEndpoints.AdminRole)).Succeeded);
        }

        await TestUsers.LoginAsync(user.Http, user.Email, user.Password);
        using var allowed = await user.Http.GetAsync("/api/admin/audit", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
    }

    /// <summary>SR-07: user B cannot read or move money from user A's account; A's balance is untouched.</summary>
    [Fact]
    public async Task User_cannot_read_or_change_another_users_account()
    {
        await using var factory = new AppFactory(db.Settings());
        using var alice = await TestUsers.SignUpAsync(factory);
        using var bob = await TestUsers.SignUpAsync(factory);
        var aliceAccount = await alice.OpenAccountAsync(100m);
        var bobAccount = await bob.OpenAccountAsync(0m);

        using var read = await bob.Http.GetAsync($"/api/accounts/{aliceAccount.Id}", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);

        using var steal = await bob.TransferAsync(aliceAccount.Id, bobAccount.Id, 50m, Guid.NewGuid().ToString("N"));
        Assert.Equal(HttpStatusCode.NotFound, steal.StatusCode);

        var bobList = await bob.Http.GetFromJsonAsync<List<AccountDto>>("/api/accounts", TestContext.Current.CancellationToken);
        Assert.DoesNotContain(bobList!, a => a.Id == aliceAccount.Id);
        Assert.Equal(100m, (await alice.GetAccountAsync(aliceAccount.Id)).Balance);
        Assert.Equal(0m, (await bob.GetAccountAsync(bobAccount.Id)).Balance);
    }
}
