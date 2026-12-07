namespace Pantry.Api.Common;

public class LjubljanaClock(TimeProvider time) : IClock
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Ljubljana");

    public DateTimeOffset UtcNow => time.GetUtcNow();
    public DateOnly Today => ToLocalDate(UtcNow);

    public DateOnly ToLocalDate(DateTimeOffset utc) => DateOnly.FromDateTime(ToLocalTime(utc));

    public DateTime ToLocalTime(DateTimeOffset utc) => TimeZoneInfo.ConvertTime(utc, Zone).DateTime;
}
