namespace Pantry.Api.Common;

public interface IClock
{
    DateTimeOffset UtcNow { get; }

    /// <summary>The current calendar day in Ljubljana. The only source of "today" in the app.</summary>
    DateOnly Today { get; }

    DateOnly ToLocalDate(DateTimeOffset utc);

    DateTime ToLocalTime(DateTimeOffset utc);
}
