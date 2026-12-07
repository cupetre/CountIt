using Pantry.Api.Common;

namespace Pantry.Api.Tests.Infrastructure;

/// <summary>A clock tests can set. Local dates go through the real Ljubljana rules.</summary>
public class FixedClock(DateTimeOffset now) : IClock
{
    private static readonly LjubljanaClock Zone = new(TimeProvider.System);

    public DateTimeOffset UtcNow { get; set; } = now;
    public DateOnly Today => ToLocalDate(UtcNow);
    public DateOnly ToLocalDate(DateTimeOffset utc) => Zone.ToLocalDate(utc);
    public DateTime ToLocalTime(DateTimeOffset utc) => Zone.ToLocalTime(utc);
}
