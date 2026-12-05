using Microsoft.AspNetCore.Identity;

namespace App.Infrastructure.Identity;

/// <summary>An individual end-user identity (ASP.NET Core Identity, password hashed with PBKDF2).</summary>
public sealed class AppUser : IdentityUser<Guid>;
