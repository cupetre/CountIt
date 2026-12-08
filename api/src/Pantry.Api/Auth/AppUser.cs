using Microsoft.AspNetCore.Identity;

namespace Pantry.Api.Auth;

public class AppUser : IdentityUser<Guid>
{
    /// <summary>The owner invites people. It is the OWNER_EMAIL account, or the first account when none is set.</summary>
    public bool IsOwner { get; set; }

    /// <summary>When the account was made. Days before it have nothing to show.</summary>
    public DateTimeOffset? CreatedAt { get; set; }
}
