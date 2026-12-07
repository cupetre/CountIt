namespace Pantry.Api.Auth;

/// <summary>An email the owner has let in. Only invited emails (and the owner) can create an account.</summary>
public class Invite
{
    /// <summary>Lower case and trimmed, so "Ana@Mail.com " and "ana@mail.com" are the same invite.</summary>
    public required string Email { get; init; }
    public DateTimeOffset InvitedAt { get; init; }

    public static string Clean(string email) => email.Trim().ToLowerInvariant();
}

public static class Invites
{
    /// <summary>
    /// Invites the emails in the server's settings (INVITE_EMAILS, separated by commas or spaces), so people can sign up
    /// before the owner has opened the app. Emails already invited stay as they are.
    /// </summary>
    public static async Task SeedAsync(Data.PantryDbContext db, string? emails, Common.IClock clock, CancellationToken ct)
    {
        var wanted = (emails ?? "").Split([',', ' ', ';', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(Invite.Clean).Where(e => e.Contains('@')).Distinct().ToList();
        if (wanted.Count == 0) return;
        var known = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions
            .ToListAsync(db.Invites.Where(i => wanted.Contains(i.Email)).Select(i => i.Email), ct);
        db.Invites.AddRange(wanted.Except(known).Select(e => new Invite { Email = e, InvitedAt = clock.UtcNow }));
        await db.SaveChangesAsync(ct);
    }
}
