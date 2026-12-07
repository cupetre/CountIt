namespace Pantry.Api.Auth;

/// <summary>An email the owner has let in. Only invited emails (and the owner) can create an account.</summary>
public class Invite
{
    /// <summary>Lower case and trimmed, so "Ana@Mail.com " and "ana@mail.com" are the same invite.</summary>
    public required string Email { get; init; }
    public DateTimeOffset InvitedAt { get; init; }

    public static string Clean(string email) => email.Trim().ToLowerInvariant();
}
