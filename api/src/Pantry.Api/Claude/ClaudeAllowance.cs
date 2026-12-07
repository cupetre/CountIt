using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Pantry.Api.Common;
using Pantry.Api.Data;

namespace Pantry.Api.Claude;

/// <summary>How many times one person used Claude on one day.</summary>
public class ClaudeUsage
{
    public Guid UserId { get; init; }
    public DateOnly LocalDate { get; init; }
    public int Calls { get; init; }
}

/// <summary>
/// The owner pays for every Claude reading, so each person gets a number of them a day.
/// When they're used up, the free readers take over where they can.
/// </summary>
public class ClaudeAllowance(PantryDbContext db, IClock clock, IOptions<ClaudeOptions> options)
{
    public int DailyLimit => options.Value.DailyLimitPerPerson;

    public static string UsedUp(int limit) =>
        $"You've used today's {limit} AI readings. They're back tomorrow.";

    /// <summary>Counts one reading for today. False when today's are used up.</summary>
    public async Task<bool> TryUseAsync(Guid userId, CancellationToken ct)
    {
        var limit = DailyLimit;
        if (limit <= 0) return true;
        var today = clock.Today;
        // One statement, so two readings at the same moment can't both take the last one.
        var counted = await db.Database.ExecuteSqlAsync($"""
            INSERT INTO "ClaudeUsage" ("UserId", "LocalDate", "Calls") VALUES ({userId}, {today}, 1)
            ON CONFLICT ("UserId", "LocalDate") DO UPDATE SET "Calls" = "ClaudeUsage"."Calls" + 1
            WHERE "ClaudeUsage"."Calls" < {limit}
            """, ct);
        return counted > 0;
    }
}
